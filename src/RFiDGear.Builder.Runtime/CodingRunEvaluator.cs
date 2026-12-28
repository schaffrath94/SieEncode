using System.Security.Cryptography;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

public sealed record VerificationExpectation(string Output, string Path, byte[] ExpectedBytes, long BaselineLastWriteTicksUtc);
public enum CodingRunState { Waiting, Successful, Failed }
public sealed record CodingVerificationSummary(int Expected, int FreshAndMatching, int Waiting, int Mismatched);
public sealed record CodingRunEvaluation(CodingRunState State, string Detail, string FailureCategory,
    RFiDGearDiagnosticSignal Signal, RfPrjTaskSummary? Task, RFiDGearStructuredRunEvidence? StructuredRun = null,
    CodingVerificationSummary? Verification = null);

public static class CodingRunProcessExitPolicy
{
    public static CodingRunEvaluation Finalize(CodingRunEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        if (evaluation.State != CodingRunState.Waiting) return evaluation;
        if (evaluation.StructuredRun is { Correlated: true, TerminalEvent: "TaskLoop.Success" })
        {
            var signal = new RFiDGearDiagnosticSignal(true, true, "Readback", "Verifikation",
                "RFiDGear wurde terminal erfolgreich beendet, aber die finale Dateiverifikation ist unvollständig.", null, "Readback / Verifikation", "");
            return new CodingRunEvaluation(CodingRunState.Failed,
                "RFiDGear meldete TaskLoop.Success; mindestens ein finaler Readback fehlt oder ist zu alt.",
                "Readback / Verifikation", signal, null, evaluation.StructuredRun, evaluation.Verification);
        }
        var missingTerminal = new RFiDGearDiagnosticSignal(true, true, "Prozessende", "Runtime",
            "RFiDGear wurde beendet, ohne einen korrelierten terminalen Laufstatus zu protokollieren.", null, "Runtime", "");
        return new CodingRunEvaluation(CodingRunState.Failed,
            "RFiDGear wurde vor einem belastbaren Laufabschluss beendet.", "RFiDGear-Prozess / terminaler Laufnachweis",
            missingTerminal, null, evaluation.StructuredRun, evaluation.Verification);
    }
}

public static class CodingRunEvaluator
{
    public static CodingRunEvaluation Evaluate(
        IReadOnlyList<VerificationExpectation> expectations,
        string? logDelta,
        IReadOnlyList<RfPrjTaskSummary>? taskMap = null,
        IEnumerable<string>? knownSecrets = null)
    {
        ArgumentNullException.ThrowIfNull(expectations);
        var signal = RFiDGearDiagnosticParser.Parse(logDelta, knownSecrets);
        var task = taskMap is null ? null : RFiDGearDiagnosticParser.CorrelateTask(signal, taskMap);
        var structured = taskMap is null ? RFiDGearStructuredRunEvidence.Empty : RFiDGearStructuredRunParser.Parse(logDelta, taskMap);
        var waiting = new List<string>();
        var mismatches = new List<string>();
        var matching = 0;
        foreach (var expectation in expectations)
        {
            var state = CompareHexFile(expectation.Path, expectation.ExpectedBytes.Length,
                SHA256.HashData(expectation.ExpectedBytes), expectation.BaselineLastWriteTicksUtc);
            if (state == ReadbackState.Matched) matching++;
            else if (state == ReadbackState.Different) mismatches.Add(expectation.Output);
            else waiting.Add(expectation.Output);
        }
        var verification = new CodingVerificationSummary(expectations.Count, matching, waiting.Count, mismatches.Count);
        var structuredFailure = structured.TerminalEvent == "TaskLoop.Failure"
            ? structured.TaskOutcomes.FirstOrDefault(item => string.Equals(item.Outcome, "Failed", StringComparison.OrdinalIgnoreCase))
            : null;
        if (structuredFailure is not null && taskMap is not null &&
            structuredFailure.Position >= 0 && structuredFailure.Position < taskMap.Count)
        {
            var failedTask = taskMap[structuredFailure.Position];
            var missingInput = failedTask.Type == "WriteData" && !string.IsNullOrWhiteSpace(failedTask.InputPath) && !File.Exists(failedTask.InputPath);
            var category = missingInput
                ? "Eingabedaten / Payload"
                : RFiDGearDiagnosticParser.Classify(structuredFailure.ErrorCode);
            var detail = missingInput
                ? $"Datensatz nicht vorbereitet oder unvollständig: Die Payloaddatei '{Path.GetFileName(failedTask.InputPath)}' fehlt. RFiDGear konnte Task {failedTask.Index} (WriteData) deshalb nicht ausführen."
                : $"RFiDGear meldet Task {failedTask.Index} ({failedTask.Type}) als fehlgeschlagen. Fehlercode: {structuredFailure.ErrorCode}.";
            var structuredSignal = new RFiDGearDiagnosticSignal(true, true, category, "high", detail,
                structuredFailure.Position, "TaskLoop.Failure", signal.SanitizedText);
            return new CodingRunEvaluation(CodingRunState.Failed, detail, category, structuredSignal, failedTask, structured, verification);
        }
        if (signal.StrongFailure)
            return new CodingRunEvaluation(CodingRunState.Failed, signal.Summary, signal.Category, signal, task, structured, verification);
        if (mismatches.Count > 0)
            return new CodingRunEvaluation(CodingRunState.Failed, "Readback-Abweichung: " + string.Join(" | ", mismatches), "Readback / Verifikation", signal, task, structured, verification);
        if (waiting.Count > 0)
            return new CodingRunEvaluation(CodingRunState.Waiting, "Noch keine neue vollständige finale Verifikation für: " + string.Join(", ", waiting), "", signal, task, structured, verification);
        return new CodingRunEvaluation(CodingRunState.Successful, "Alle finalen Verifikations-Reads wurden nach dem Lauf aktualisiert und entsprechen den erwarteten Payloads.", "", signal, task, structured, verification);
    }

    public static IReadOnlyList<VerificationExpectation> CaptureBaseline(string projectDirectory, string verificationDirectory, IReadOnlyList<PayloadArtifact> payloads)
    {
        var root = Path.GetFullPath(projectDirectory);
        return payloads.Select(payload =>
        {
            var path = Path.GetFullPath(Path.Combine(root, verificationDirectory, payload.Output));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Verification-Pfad verlässt den Projektordner: {payload.Output}");
            return new VerificationExpectation(payload.Output, path, payload.Bytes, File.Exists(path) ? new FileInfo(path).LastWriteTimeUtc.Ticks : 0);
        }).ToArray();
    }

    internal enum ReadbackState { Unconfirmed, Matched, Different }

    // One bounded, stable file. Studio's historical text files may contain ASCII
    // whitespace. The reviewed bridge emits exactly two consecutive digits per byte.
    // No original or expected content is returned in a diagnostic.
    internal static ReadbackState CompareHexFile(string path, int length, ReadOnlySpan<byte> expectedDigest,
        long baselineTicks = 0, bool contiguous = false)
    {
        if (length is < 1 or > 65535 || expectedDigest.Length != SHA256.HashSizeInBytes)
            return ReadbackState.Unconfirmed;
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return ReadbackState.Unconfirmed;
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (File.GetLastWriteTimeUtc(input.SafeFileHandle).Ticks <= baselineTicks ||
                input.Length < length * 2 || input.Length > (contiguous ? length * 2 : 8 * length + 16))
                return ReadbackState.Unconfirmed;

            var data = new byte[length];
            try
            {
                int digits = 0;
                if (!contiguous)
                {
                    if (input.ReadByte() == 0xEF)
                    {
                        if (input.ReadByte() != 0xBB || input.ReadByte() != 0xBF) return ReadbackState.Unconfirmed;
                    }
                    else input.Position = 0;
                }
                for (int c; (c = input.ReadByte()) != -1;)
                {
                    if (!contiguous && c is ' ' or '\r' or '\n' or '\t') continue;
                    int nibble = c switch
                    {
                        >= '0' and <= '9' => c - '0',
                        >= 'A' and <= 'F' => c - 'A' + 10,
                        >= 'a' and <= 'f' => c - 'a' + 10,
                        _ => -1
                    };
                    if (nibble < 0 || digits >= length * 2) return ReadbackState.Unconfirmed;
                    if ((digits & 1) == 0) data[digits / 2] = (byte)(nibble << 4);
                    else data[digits / 2] |= (byte)nibble;
                    digits++;
                }
                if (digits != length * 2) return ReadbackState.Unconfirmed;
                return CryptographicOperations.FixedTimeEquals(SHA256.HashData(data), expectedDigest)
                    ? ReadbackState.Matched : ReadbackState.Different;
            }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ReadbackState.Unconfirmed;
        }
    }
}
