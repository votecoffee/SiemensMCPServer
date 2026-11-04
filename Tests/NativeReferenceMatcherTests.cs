using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeReferenceMatcherTests
{
    // Retained pre-repair reference decision, including the original regex and
    // per-file PID formatting. This oracle is source-level, not an old binary.
    private static IEnumerable<string> Oracle(IndexClaim[] claims, string text)
    {
        var numeric = new HashSet<string>(Regex.Matches(text, "(?<![0-9])[0-9]{1,10}(?![0-9])").Cast<Match>().Select(m => m.Value));
        foreach (var claim in claims)
            if (text.Contains(claim.Generation) || text.Contains(claim.Owner.CreationFileTime)
                || numeric.Contains(claim.Owner.Pid.ToString(CultureInfo.InvariantCulture))) yield return claim.Generation;
    }
    private static IndexClaim Claim(string generation, string created, int pid)
        => new IndexClaim { Generation = generation, Owner = new IndexOwner { CreationFileTime = created, Pid = pid } };

    [Fact]
    public void MatchesOldOracleForDigitBoundariesAndOverlappingLiteralsWithBoundedAllocation()
    {
        var edgeClaims = new[] {
            Claim(new string('a', 32), "134000000000000001", 1),
            Claim(new string('a', 31) + "b", "34000000000000001", 1),
            Claim("b" + new string('a', 31), "40000000000000001", int.MaxValue),
            Claim(new string('b', 32), "50000000000000001", 0),
            Claim(new string('c', 32), "60000000000000001", -1)
        };
        var matcher = new NativeReferenceMatcher(edgeClaims);
        string[] edges = { "", "0", "00", "1", "01", "001", "0000000001", "00000000001", "2147483647", "02147483647", "21474836470", "2147483648", "9999999999", "99999999999", "-1", "+1", "1.0", "x1y", "\u06611\u0662", "\u09671\u0968", "\0\ud8001\udfff", new string('A', 40), "b" + new string('a', 32) + "b", "000134000000000000001000" };
        int cases = 0;
        foreach (string text in edges) { Assert.Equal(Oracle(edgeClaims, text), matcher.Matches(text)); cases++; }
        var random = new Random(113050); string[] fragments = edges.Concat(new[] { "abc", "[]{}:\"", "1234567890", "\u00e9\u03bb\u4e2d", " " }).ToArray();
        for (int n = 0; n < 512; n++) {
            string text = string.Concat(Enumerable.Range(0, 12).Select(_ => fragments[random.Next(fragments.Length)]));
            Assert.Equal(Oracle(edgeClaims, text), matcher.Matches(text)); cases++;
        }
        // Empty creation spellings and a literal that matches a substring still
        // retain their original conservative behavior, even for invalid owners.
        var empty = new[] { Claim(new string('d', 32), "", 7) };
        Assert.Equal(Oracle(empty, "unrelated"), new NativeReferenceMatcher(empty).Matches("unrelated")); cases++;

        var claims = Enumerable.Range(0, 128).Select(n => Claim(n.ToString("x32"), (134000000000000000L + n).ToString(CultureInfo.InvariantCulture), 12000 + n)).ToArray();
        var optimized = new NativeReferenceMatcher(claims);
        var texts = new string[32];
        for (int file = 0; file < texts.Length; file++) {
            var text = new StringBuilder();
            for (int n = 0; n < 2048; n++) text.Append("{\"pid\":").Append(12000 + n % 128).Append(",\"value\":").Append(n + file * 4096).Append(",\"mask\":9999999999,\"zero\":001,\"utf\":\"\u4e2d\"}\n");
            if (file % 3 == 0) text.Append(claims[file].Generation).Append(claims[127 - file].Owner.CreationFileTime);
            texts[file] = text.ToString();
            Assert.Equal(Oracle(claims, texts[file]), optimized.Matches(texts[file])); cases++;
        }
        Oracle(claims, texts[0]).ToArray(); optimized.Matches(texts[0]).ToArray();
        long before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        var oldHits = texts.Select(text => Oracle(claims, text).ToArray()).ToArray(); watch.Stop();
        long oldMilliseconds = watch.ElapsedMilliseconds, oldAllocated = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        var newHits = texts.Select(text => optimized.Matches(text).ToArray()).ToArray(); watch.Stop();
        long newMilliseconds = watch.ElapsedMilliseconds, newAllocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(JsonSerializer.Serialize(oldHits), JsonSerializer.Serialize(newHits));
        Assert.True(newAllocated < oldAllocated, "The new path must allocate fewer bytes than the retained regex oracle.");
        string signature = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(newHits)))).ToLowerInvariant();
        Console.WriteLine(JsonSerializer.Serialize(new { state = "reference-matcher-old-new-parity-and-allocation-passed", parityCases = cases, claims = claims.Length, componentFiles = texts.Length, componentCharacters = texts.Sum(t => t.Length), oldMilliseconds, newMilliseconds, oldAllocatedBytes = oldAllocated, newAllocatedBytes = newAllocated, orderedHitsSha256 = signature, referenceCoverageChanged = false, sourceOracleNotPreviousRuntimeBinary = true, nativeCalls = 0, installedScanTested = false }));
    }
}
