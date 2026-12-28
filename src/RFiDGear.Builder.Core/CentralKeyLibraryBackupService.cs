using System.Security.Cryptography;

namespace RFiDGear.Builder.Core;

public sealed record CentralKeyLibraryBackupReference(CentralKeyLibraryHead Head,
    string AdministratorFingerprint, string ManifestSha256);

public sealed record CentralKeyLibraryBackupResult(string Directory,
    CentralKeyLibraryBackupReference Reference, int AuditCount);

/// <summary>Cold backup of an existing headless server, and isolated restore.
/// Stop all server processes/writers before capturing. No network endpoint,
/// trust enrollment, new revision or activation is performed here.</summary>
public static class CentralKeyLibraryBackupService
{
    private const string Format = "SieEncode-Central-Cold-Backup";
    private const string StateName = "central-state.json";
    private const string ManifestName = "CENTRAL-BACKUP.json";
    private const string InactiveName = "NOT-ACTIVATED.json";
    private const string InactiveStatus = "CentralColdRecoveryNotActivated";
    private sealed record InactiveMarker(string Status, CentralKeyLibraryBackupReference Reference, int AuditCount);
    private const int MaximumStateBytes = 32 * 1024 * 1024;
    private const int MaximumAuditBytes = 64 * 1024;
    private const int MaximumAuditRecords = 100000;
    private const int MaximumManifestBytes = 16 * 1024 * 1024;
    private sealed record AuditFile(string Id, string Sha256);
    private sealed record Manifest(string Format, int Version, CentralKeyLibraryHead Head,
        string AdministratorFingerprint, string StateSha256, AuditFile[] Audit);

    public static CentralKeyLibraryBackupResult CreateCold(string stoppedStatePath,
        string backupWorkspace, CentralKeyLibraryHead independentlyConfirmedHead,
        string independentlyConfirmedAdministratorFingerprint)
    {
        ArgumentNullException.ThrowIfNull(independentlyConfirmedHead);
        var source = Path.GetFullPath(stoppedStatePath);
        var center = new CentralKeyLibraryStore(source, independentlyConfirmedHead.LibraryId);
        center.VerifyBackupState(independentlyConfirmedHead, independentlyConfirmedAdministratorFingerprint);
        var sourceRevision = ConcurrentFileWriter.Capture(source);
        var originalAudit = CaptureAudit(source + ".audit");
        return Publish(backupWorkspace, isolated: false, staging =>
        {
            var state = Path.Combine(staging, StateName);
            var hash = CopyFile(source, state, MaximumStateBytes);
            if (hash != sourceRevision.Sha256)
                throw new ConcurrentFileChangeException(source);
            var auditDirectory = state + ".audit";
            Directory.CreateDirectory(auditDirectory);
            foreach (var id in originalAudit)
                CopyFile(Path.Combine(source + ".audit", id + ".json"),
                    Path.Combine(auditDirectory, id + ".json"), MaximumAuditBytes);
            var manifest = Inspect(staging, independentlyConfirmedHead,
                independentlyConfirmedAdministratorFingerprint);
            // Detect ordinary concurrent changes, but this is NOT a replacement
            // for an externally enforced maintenance window.
            if (ConcurrentFileWriter.Capture(source) != sourceRevision ||
                !CaptureAudit(source + ".audit").SequenceEqual(originalAudit) ||
                manifest.Audit.Any(a => ConcurrentFileWriter.Capture(
                    Path.Combine(source + ".audit", a.Id + ".json")).Sha256 != a.Sha256))
                throw new ConcurrentFileChangeException(source);
            var bytes = KeyLibrarySyncWire.Write(manifest);
            if (bytes.Length > MaximumManifestBytes)
                throw new InvalidDataException("Zentrales Sicherungsverzeichnis ist zu groß.");
            WriteNew(Path.Combine(staging, ManifestName), bytes);
            var reference = new CentralKeyLibraryBackupReference(independentlyConfirmedHead,
                independentlyConfirmedAdministratorFingerprint, Hash(bytes));
            return (reference, manifest.Audit.Length);
        });
    }

    // A reference from the archive itself is not sufficient. A separately
    // confirmed CURRENT head is mandatory even if the old archive is authentic.
    public static CentralKeyLibraryBackupResult RestoreIsolated(string backupDirectory,
        string recoveryWorkspace, CentralKeyLibraryBackupReference independentlyConfirmed,
        CentralKeyLibraryHead independentlyConfirmedCurrentHead)
    {
        ArgumentNullException.ThrowIfNull(independentlyConfirmed);
        if (independentlyConfirmed.Head != independentlyConfirmedCurrentHead)
            throw new CryptographicException("Historischer Zentralstand darf nicht automatisch wieder in Betrieb gehen.");
        var source = Path.GetFullPath(backupDirectory);
        var (manifest, bytes) = ReadConfirmedManifest(source, independentlyConfirmed);
        return Publish(recoveryWorkspace, isolated: true, staging =>
        {
            var state = Path.Combine(staging, StateName);
            if (CopyFile(Path.Combine(source, StateName), state, MaximumStateBytes) != manifest.StateSha256)
                throw new CryptographicException("Zentraler Sicherungsbestand wurde während der Wiederherstellung verändert.");
            Directory.CreateDirectory(state + ".audit");
            foreach (var audit in manifest.Audit)
                if (CopyFile(Path.Combine(source, StateName + ".audit", audit.Id + ".json"),
                    Path.Combine(state + ".audit", audit.Id + ".json"), MaximumAuditBytes) != audit.Sha256)
                    throw new CryptographicException("Audit-Sicherung wurde während der Wiederherstellung verändert.");
            RequireManifest(Inspect(staging, manifest.Head, manifest.AdministratorFingerprint), manifest);
            WriteNew(Path.Combine(staging, ManifestName), bytes);
            WriteNew(Path.Combine(staging, InactiveName), KeyLibrarySyncWire.Write(
                new InactiveMarker(InactiveStatus, independentlyConfirmed, manifest.Audit.Length)));
            return (independentlyConfirmed, manifest.Audit.Length);
        });
    }

    /// <summary>Read-only integrity check of a separately pinned cold archive.
    /// The caller must keep the archive stationary during verification. The
    /// result is evidence of the supplied snapshot, not an activation permit.</summary>
    public static int VerifyCold(string backupDirectory,
        CentralKeyLibraryBackupReference independentlyConfirmed)
    {
        ArgumentNullException.ThrowIfNull(independentlyConfirmed);
        return ReadConfirmedManifest(Path.GetFullPath(backupDirectory), independentlyConfirmed).Manifest.Audit.Length;
    }

    internal static void RequireIsolatedMarker(string source, CentralKeyLibraryBackupReference reference,
        int auditCount)
    {
        var bytes = ReadBounded(Path.Combine(source, InactiveName), CentralKeyLibraryActivation.MaximumBytes);
        var marker = KeyLibrarySyncWire.Read<InactiveMarker>(bytes, CentralKeyLibraryActivation.MaximumBytes);
        if (marker.Status != InactiveStatus || marker.Reference != reference || marker.AuditCount != auditCount)
            throw new CryptographicException("Isolierter Wiederherstellungsstand und bestätigte Sicherung stimmen nicht überein.");
    }

    private static (Manifest Manifest, byte[] Bytes) ReadConfirmedManifest(string source,
        CentralKeyLibraryBackupReference independentlyConfirmed)
    {
        RequireDirectory(source);
        var bytes = ReadBounded(Path.Combine(source, ManifestName), MaximumManifestBytes);
        if (Hash(bytes) != independentlyConfirmed.ManifestSha256)
            throw new CryptographicException("Zentrales Sicherungsverzeichnis wurde verändert.");
        var manifest = KeyLibrarySyncWire.Read<Manifest>(bytes, MaximumManifestBytes);
        if (manifest.Format != Format || manifest.Version != 1 ||
            manifest.Head != independentlyConfirmed.Head ||
            manifest.AdministratorFingerprint != independentlyConfirmed.AdministratorFingerprint ||
            manifest.Audit is null || manifest.Audit.Length > MaximumAuditRecords ||
            manifest.Audit.Any(a => a is null || !KeyLibraryAuditReview.IsCursor(a.Id)))
            throw new InvalidDataException("Ungültiges zentrales Sicherungsverzeichnis.");
        RequireManifest(Inspect(source, manifest.Head, manifest.AdministratorFingerprint), manifest);
        return (manifest, bytes);
    }

    /// <summary>Prepare a new operational directory after an independently
    /// approved, signed recovery. The old service must already be fenced.
    /// Never overwrite an existing directory or modify the isolated source.</summary>
    public static void ActivateRecovered(string isolatedDirectory, string targetStatePath,
        SignedCentralKeyLibraryActivation authorization, string independentlyConfirmedAdministratorFingerprint,
        string tlsCertificateSha256, DateTimeOffset now)
    {
        var target = Path.GetFullPath(targetStatePath);
        var targetDirectory = Path.GetDirectoryName(target)!;
        if (Path.GetFileName(target) != StateName || Directory.Exists(targetDirectory) || File.Exists(targetDirectory))
            throw new IOException("Aktivierung benötigt ein neues Dienstverzeichnis mit zentralem Standarddateinamen.");
        var parent = Path.GetDirectoryName(targetDirectory)!;
        RequireDirectory(parent);
        var source = Path.GetFullPath(isolatedDirectory);
        RequireDirectory(source);
        RequireRegularFile(Path.Combine(source, InactiveName));
        ArgumentNullException.ThrowIfNull(authorization);
        if (authorization.Payload is not { Length: > 0 and <= CentralKeyLibraryActivation.MaximumBytes } ||
            authorization.Signature is not { Length: >= 384 and <= 2048 })
            throw new InvalidDataException("Ungültiger Aktivierungsauftrag.");
        // Verify and persist exactly the same request, even when the caller reuses its buffers.
        authorization = new(authorization.Payload.ToArray(), authorization.Signature.ToArray());
        var untrusted = CentralKeyLibraryActivation.ReadClaim(authorization);
        var center = new CentralKeyLibraryStore(Path.Combine(source, StateName),
            untrusted.Reference.Head.LibraryId);
        var claim = CentralKeyLibraryActivation.Verify(authorization, center.ReadBackupEnrollment(),
            independentlyConfirmedAdministratorFingerprint, target, tlsCertificateSha256, now);

        // Reuse the complete independent manifest verification and disk readback.
        // Keep the result under its non-operational name until the final move.
        var staged = RestoreIsolated(source, parent, claim.Reference, claim.Reference.Head);
        try
        {
            RequireIsolatedMarker(source, claim.Reference, staged.AuditCount);
            WriteNew(Path.Combine(staged.Directory, "CENTRAL-ACTIVATION.json"),
                KeyLibrarySyncWire.Write(authorization));
            // The staging name itself is still blocked by the service startup gate.
            File.Delete(Path.Combine(staged.Directory, ManifestName));
            File.Delete(Path.Combine(staged.Directory, InactiveName));
            Directory.Move(staged.Directory, targetDirectory);
        }
        finally
        {
            if (Directory.Exists(staged.Directory)) Directory.Delete(staged.Directory, recursive: true);
        }
    }

    private static Manifest Inspect(string root, CentralKeyLibraryHead head, string administrator)
    {
        RequireDirectory(root);
        var state = Path.Combine(root, StateName);
        RequireRegularFile(state);
        var revision = ConcurrentFileWriter.Capture(state);
        var center = new CentralKeyLibraryStore(state, head.LibraryId);
        center.VerifyBackupState(head, administrator);
        var audits = CaptureAudit(state + ".audit").Select(id =>
        {
            var bytes = ReadBounded(Path.Combine(state + ".audit", id + ".json"), MaximumAuditBytes);
            var record = KeyLibrarySyncWire.Read<AcceptedKeyLibraryAudit>(bytes, MaximumAuditBytes);
            var entry = KeyLibraryAuditReview.ValidateRecord(record, head.LibraryId);
            if (entry.EventId.ToString("N") != id || entry.GroupId != head.GroupId ||
                record.PolicyAtAcceptance.Revision > head.Policy.Revision ||
                record.PolicyAtAcceptance.Revision == head.Policy.Revision && record.PolicyAtAcceptance != head.Policy)
                throw new CryptographicException("Audit-Datensatz passt nicht zum zentralen Sicherungsstand.");
            return new AuditFile(id, Hash(bytes));
        }).ToArray();
        if (ConcurrentFileWriter.Capture(state) != revision)
            throw new ConcurrentFileChangeException(state);
        return new(Format, 1, head, administrator, revision.Sha256, audits);
    }

    private static void RequireManifest(Manifest actual, Manifest expected)
    {
        if (actual.Head != expected.Head || actual.AdministratorFingerprint != expected.AdministratorFingerprint ||
            actual.StateSha256 != expected.StateSha256 || !actual.Audit.SequenceEqual(expected.Audit))
            throw new CryptographicException("Zentrale Sicherung oder Audit-Bestand ist unvollständig oder verändert.");
    }

    private static string[] CaptureAudit(string directory)
    {
        var ids = new List<string>();
        foreach (var id in CentralKeyLibraryAuditStore.RecordIds(directory))
        {
            if (ids.Count >= MaximumAuditRecords)
                throw new InvalidDataException("Zu viele Audit-Datensätze.");
            ids.Add(id);
        }
        return ids.OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    private static CentralKeyLibraryBackupResult Publish(string workspace, bool isolated,
        Func<string, (CentralKeyLibraryBackupReference Reference, int Count)> prepare)
    {
        var root = Path.GetFullPath(workspace);
        RequireDirectory(root);
        var id = Guid.NewGuid().ToString("N");
        var staging = Path.Combine(root, ".central-pending-" + id);
        var prefix = isolated ? "central-recovery-not-activated-" : "central-backup-";
        var destination = Path.Combine(root, prefix + id);
        Directory.CreateDirectory(staging);
        try
        {
            var result = prepare(staging);
            MovePreparedDirectory(staging, destination, result, isolated, Thread.Sleep);
            return new(destination, result.Reference, result.Count);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    internal static void MovePreparedDirectory(string staging, string destination,
        (CentralKeyLibraryBackupReference Reference, int Count) prepared, bool isolated, Action<int> wait)
    {
        // Only retry this same-directory rename. A non-sharing child handle can
        // cause ERROR_ACCESS_DENIED instead of ERROR_SHARING_VIOLATION on Windows.
        // Never repeat capture, activation or a write to an existing destination.
        const int accessDenied = unchecked((int)0x80070005);
        const int sharingViolation = unchecked((int)0x80070020);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Move(staging, destination);
                return;
            }
            catch (IOException ex) when (OperatingSystem.IsWindows() && attempt < 2 &&
                ex.HResult is accessDenied or sharingViolation &&
                Directory.Exists(staging) && !Path.Exists(destination))
            {
                wait(attempt == 0 ? 50 : 150);
                if (Path.Exists(destination)) throw;
                RequireDirectory(Path.GetDirectoryName(staging)!);
                RequireDirectory(staging);
                RequireDirectory(Path.Combine(staging, StateName + ".audit"));
                if (isolated) RequireIsolatedMarker(staging, prepared.Reference, prepared.Count);
                if (VerifyCold(staging, prepared.Reference) != prepared.Count ||
                    Directory.EnumerateFileSystemEntries(staging).Take(5).Count() != (isolated ? 4 : 3))
                    throw new CryptographicException("Vorbereitete Sicherung wurde vor dem Verschieben verändert.");
            }
        }
    }

    private static void RequireDirectory(string path)
    {
        if (!Directory.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Geschützter, nicht umgeleiteter Sicherungsordner erforderlich.");
    }

    private static void RequireRegularFile(string path)
    {
        if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Reguläre Sicherungsdatei erforderlich.");
    }

    private static byte[] ReadBounded(string path, int maximum)
    {
        RequireRegularFile(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length <= 0 || stream.Length > maximum)
            throw new InvalidDataException("Zentrale Sicherungsdatei hat ungültige Größe.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static string CopyFile(string source, string target, int maximum)
    {
        var bytes = ReadBounded(source, maximum);
        WriteNew(target, bytes);
        var hash = Hash(bytes);
        if (Hash(ReadBounded(target, maximum)) != hash)
            throw new CryptographicException("Kopierte zentrale Sicherungsdatei stimmt nicht überein.");
        return hash;
    }

    private static void WriteNew(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
