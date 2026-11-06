using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SiemensMCPServer.Middleware;

internal static partial class Cli
{
    private static string Translate(Request request, CancellationToken stopping)
    {
        using var source = File.OpenRead(request.Input);
        byte[] original = ReadBounded(source, InputLimit);
        string originalHash = TextListDocument.Hash(original);
        RequireHash(originalHash, request.Expected, "Export bytes differ from the reviewed input.");
        using var editsFile = File.OpenRead(request.Edits!);
        byte[] editsBytes = ReadBounded(editsFile, 1024 * 1024);
        TextEdit[] edits = ReadEdits(editsBytes);
        var document = ParseExport(original);
        var edited = document.Edit(edits);
        // The shared serializer preserves XML content and entitizes literal CR.
        byte[] candidate = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" + edited.ToXml());
        if (candidate.Length > InputLimit) throw new InvalidDataException("The generated copy exceeds 4 MiB.");
        string candidateHash = TextListDocument.Hash(candidate);
        var readback = ParseExport(candidate);
        VerifyRows(document, edited, readback, edits);
        bool write = request.Operation == WriteOperation;
        string report = BoundOutput(new {
            schemaVersion = 1, operation = request.Operation, status = "ok", version = Version,
            input = new { path = request.Input, bytes = original.Length, sha256 = originalHash, semanticFingerprint = document.Fingerprint },
            editRequest = new { path = request.Edits, sha256 = TextListDocument.Hash(editsBytes), edits },
            candidate = new { bytes = candidate.Length, sha256 = candidateHash, semanticFingerprint = readback.Fingerprint, encoding = "UTF-8" },
            output = write ? new { path = request.Output, sha256 = candidateHash, readbackVerified = true } : null,
            translationRowsVerified = readback.Read().Length, nativeOperationsPerformed = false, ownedChildren = 0
        });
        if (write) {
            RequireHash(candidateHash, request.Candidate, "Recomputed candidate differs from the reviewed preview.");
            WriteCopy(request.Output!, candidate, candidateHash, stopping);
        }
        return report;
    }

    private static TextEdit[] ReadEdits(byte[] bytes)
    {
        ReadOnlyMemory<byte> content = bytes;
        if (bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble)) content = content[Encoding.UTF8.Preamble.Length..];
        using var json = JsonDocument.Parse(content);
        if (json.RootElement.ValueKind != JsonValueKind.Array || json.RootElement.GetArrayLength() is < 1 or > 100)
            throw new InvalidDataException("The edit request must contain an array of 1 to 100 edits.");
        return json.RootElement.EnumerateArray().Select(item => {
            if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Each edit must be an object.");
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in item.EnumerateObject()) {
                if (field.Name is not ("entry" or "culture" or "expectedText" or "newText") || field.Value.ValueKind != JsonValueKind.String ||
                    !fields.TryAdd(field.Name, field.Value.GetString()!))
                    throw new InvalidDataException("An edit requires four unique string fields: entry, culture, expectedText and newText.");
            }
            if (fields.Count != 4 || string.IsNullOrWhiteSpace(fields["entry"]) || string.IsNullOrWhiteSpace(fields["culture"]) || fields["expectedText"] == fields["newText"])
                throw new InvalidDataException("Each edit requires an entry, culture and changed text.");
            return new TextEdit { Entry = fields["entry"], Culture = fields["culture"], ExpectedText = fields["expectedText"], NewText = fields["newText"] };
        }).ToArray();
    }

    private static void VerifyRows(TextListDocument original, TextListDocument expected, TextListDocument readback, TextEdit[] edits)
    {
        static (string, string) Key(string entry, string culture) => (entry, culture.ToUpperInvariant());
        var replacements = edits.ToDictionary(edit => Key(edit.Entry, edit.Culture), edit => edit.NewText);
        var before = original.Read();
        var after = readback.Read();
        if (original.Name != readback.Name || expected.Fingerprint != readback.Fingerprint || before.Length != after.Length ||
            !before.Zip(after).All(pair => pair.First.Entry == pair.Second.Entry && pair.First.Culture == pair.Second.Culture &&
                pair.First.Editable == pair.Second.Editable && pair.Second.Text == replacements.GetValueOrDefault(Key(pair.First.Entry, pair.First.Culture), pair.First.Text)))
            throw new InvalidDataException("Translation readback differs from the requested edit or changes another exported row.");
    }

    private static void WriteCopy(string output, byte[] candidate, string expected, CancellationToken stopping)
    {
        string directory = Path.GetDirectoryName(output)!;
        string staging = Path.Combine(directory, ".siemens-translation-" + Guid.NewGuid().ToString("N") + ".tmp");
        stopping.ThrowIfCancellationRequested();
        bool created = false;
        try {
            using (var file = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                created = true;
                file.Write(candidate);
                file.Flush(flushToDisk: true);
            }
            stopping.ThrowIfCancellationRequested();
            File.Move(staging, output, overwrite: false);
            created = false;
            using var readback = File.OpenRead(output);
            RequireHash(TextListDocument.Hash(ReadBounded(readback, InputLimit)), expected,
                "Published copy no longer matches its preview. Inspect the output before another attempt.");
        }
        finally { if (created) File.Delete(staging); }
    }

    private static string PlanNativeCopy(Request request, CancellationToken stopping)
    {
        if (File.Exists(request.Output) || Directory.Exists(request.Output) || request.Hmi!.Length > 128 || request.TextList!.Length > 128)
            throw new InvalidDataException("Choose a new disposable copy directory and bounded HMI/text-list names.");
        using var archive = File.OpenRead(request.Input);
        if (archive.Length is < 1 or > 2L * 1024 * 1024 * 1024) throw new InvalidDataException("Archive must be between 1 byte and 2 GiB.");
        string hash = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        stopping.ThrowIfCancellationRequested();
        RequireHash(hash, request.Expected, "Archive bytes differ from the reviewed input.");
        return BoundOutput(new {
            schemaVersion = 1, operation = NativePlanOperation, status = "planned", version = Version,
            archive = new { path = request.Input, bytes = archive.Length, sha256 = hash, tiaVersion = "V15.1" },
            target = new { copyRoot = request.Output, hmi = request.Hmi, textList = request.TextList },
            stages = new[] { "retrieve-archive-to-fresh-copy", "open-and-verify-exact-copy", "read-and-export-selected-text-list",
                "preview-and-write-reviewed-export-copy", "import-into-disposable-project-copy", "re-export-and-verify-readback" },
            execution = "Coordinated local TIA and desktop transfer workflow. No standalone native executor in this release.",
            nativeOperationsPerformed = false, ownedChildren = 0
        });
    }

    private static TextListDocument ParseExport(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return TextListDocument.FromExport(stream);
    }

    private static byte[] ReadBounded(FileStream stream, int limit)
    {
        if (stream.Length < 1 || stream.Length > limit) throw new InvalidDataException($"Input must be between 1 and {limit} bytes.");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static void RequireHash(string observed, string? expected, string message)
    {
        if (observed != expected) throw new InvalidDataException(message);
    }
}
