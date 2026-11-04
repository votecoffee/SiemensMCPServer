using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class SinglePassReferenceV2Tests
{
    [Fact]
    public void OrdinalOverlapsUnicodeEmptyLiteralsDuplicateOwnersAndAll128BitsMatchLiteralOracle() {
        var claims = Enumerable.Range(0, 128).Select(n => new IndexClaim {
            Generation = n % 3 == 0 ? "\ud800\u03bb" + new string('a', n % 5) : "prefix" + n.ToString("x32"),
            Owner = new IndexOwner { Pid = n % 7 == 0 ? 1 : n + 12000, CreationFileTime = n == 127 ? "" : n % 4 == 0 ? "\u4e2d\udfff" : (134000000000000000L + n).ToString(CultureInfo.InvariantCulture) }
        }).ToArray();
        var matcher = new NativeReferenceMatcher(claims);
        string[] cases = { "", "\ud800\u03bbaaaaaa", "\u4e2d\udfff\ud800\u03bb", "1 01 00000000001 -1 \u06611\u0662", "134000000000000063000134000000000000064", string.Concat(claims.Select(c => c.Generation)), "prefix" + 127.ToString("x32") };
        foreach (string text in cases) {
            var numbers = Regex.Matches(text, "(?<![0-9])[0-9]{1,10}(?![0-9])").Cast<Match>().Select(m => m.Value).ToHashSet();
            var expected = claims.Where(c => text.IndexOf(c.Generation, StringComparison.Ordinal) >= 0 || text.IndexOf(c.Owner.CreationFileTime, StringComparison.Ordinal) >= 0 || numbers.Contains(c.Owner.Pid.ToString(CultureInfo.InvariantCulture))).Select(c => c.Generation);
            Assert.Equal(expected, matcher.Matches(text));
        }
        Assert.Empty(new NativeReferenceMatcher(Array.Empty<IndexClaim>()).Matches("123abc"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NativeReferenceMatcher(claims.Concat(claims.Take(1)).ToArray()));
    }
}
