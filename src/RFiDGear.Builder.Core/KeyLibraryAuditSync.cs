using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RFiDGear.Builder.Core;

public sealed record SignedKeyLibraryAudit(byte[] Payload, byte[] Signature);
public sealed record KeyLibraryAuditReceipt(Guid EventId, string PayloadSha256, DateTimeOffset AcceptedAt);
public sealed record AcceptedKeyLibraryAudit(KeyLibraryAuditReceipt Receipt,
    SignedKeyLibraryAudit Report, byte[] DeviceCertificate, GroupPolicyCheckpoint PolicyAtAcceptance);

/// <summary>Device-signed disclosure reports, not proof that the reported
/// historical action actually occurred. No secret fields are defined.</summary>
public static class KeyLibraryAuditSync
{
    public const int MaximumBytes = 16 * 1024;
    public static SignedKeyLibraryAudit Sign(KeyLibraryDisclosureEvent entry, X509Certificate2 identity)
    {
        Validate(entry);
        if (entry.DeviceFingerprint != CertificateVaultService.Fingerprint(identity))
            throw new CryptographicException("Audit-Gerät stimmt nicht überein.");
        using var key = identity.GetRSAPrivateKey();
        if (key is null || key.KeySize < 3072) throw new CryptographicException("Privater Audit-Zugang fehlt.");
        var payload = KeyLibrarySyncWire.Write(entry);
        return new(payload, key.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
    }

    public static KeyLibraryDisclosureEvent Parse(SignedKeyLibraryAudit report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Signature is not { Length: >= 384 and <= 2048 })
            throw new CryptographicException("Ungültige Audit-Signatur.");
        var entry = KeyLibrarySyncWire.Read<KeyLibraryDisclosureEvent>(report.Payload, MaximumBytes);
        Validate(entry);
        if (!report.Payload.SequenceEqual(KeyLibrarySyncWire.Write(entry)))
            throw new InvalidDataException("Nicht kanonischer Audit-Nachweis.");
        return entry;
    }

    public static KeyLibraryDisclosureEvent Verify(SignedKeyLibraryAudit report, X509Certificate2 identity)
    {
        var entry = Parse(report);
        using var key = identity.GetRSAPublicKey();
        if (entry.DeviceFingerprint != CertificateVaultService.Fingerprint(identity) ||
            key is null || key.KeySize < 3072 || report.Signature.Length != key.KeySize / 8 ||
            !key.VerifyData(report.Payload, report.Signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new CryptographicException("Audit-Signatur oder Geräteidentität ungültig.");
        return entry;
    }

    public static string Digest(SignedKeyLibraryAudit report) =>
        Convert.ToHexString(SHA256.HashData(report.Payload));

    private static void Validate(KeyLibraryDisclosureEvent entry)
    {
        if (entry is null || entry.EventId == Guid.Empty || entry.LibraryId == Guid.Empty ||
            entry.CustomerId == Guid.Empty || entry.KeyId == Guid.Empty || entry.Version < 1 ||
            entry.CatalogRevision < 1 || entry.Policy is null || entry.Policy.Revision < 1 ||
            !Sha(entry.Policy.PayloadSha256) || !Sha(entry.DeviceFingerprint) ||
            !Id(entry.PersonId) || !Id(entry.GroupId) || entry.Time == default ||
            entry.Operation is not ("view-requested" or "copy-requested"))
            throw new InvalidDataException("Ungültiger Audit-Nachweis.");
    }

    private static bool Sha(string? s) => s is { Length: 64 } &&
        s.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static bool Id(string? s) => s is { Length: > 0 and <= 128 } &&
        s.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
}

/// <summary>Independent, create-once records avoid rewriting the encrypted
/// catalog for each event. Same event ID and payload is an idempotent retry.
/// Server filesystem administration is trusted; no external audit anchor.</summary>
public sealed class CentralKeyLibraryAuditStore(string directory)
{
    private static bool HasArchive(string path)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Ungültiges zentrales Audit-Verzeichnis.");
        return true;
    }

    // Both review and cold backup must see the same set of accepted events.
    // Exclude the persistent lock and temporary files used by the atomic writer.
    internal static IEnumerable<string> RecordIds(string directory)
    {
        if (!HasArchive(directory)) yield break;
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            var id = Path.GetFileNameWithoutExtension(path);
            if (!KeyLibraryAuditReview.IsCursor(id) || !path.EndsWith(".json", StringComparison.Ordinal) ||
                (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Ungültige Datei im zentralen Audit-Archiv.");
            yield return id;
        }
    }

    public KeyLibraryAuditReceipt Accept(SignedKeyLibraryAudit report, X509Certificate2 identity,
        Guid libraryId, string groupId, VerifiedGroupPolicy current, DateTimeOffset now)
    {
        var frozen = KeyLibrarySyncWire.Read<SignedKeyLibraryAudit>(KeyLibrarySyncWire.Write(report),
            KeyLibraryAuditSync.MaximumBytes);
        var entry = KeyLibraryAuditSync.Verify(frozen, identity);
        var policy = current.Policy;
        var group = policy.Groups.SingleOrDefault(g => g.Id == groupId);
        var encoded = Convert.ToBase64String(identity.RawData);
        if (entry.LibraryId != libraryId || policy.LibraryId != libraryId ||
            entry.GroupId != groupId || policy.Version != 2 || group is null ||
            !policy.People.Any(p => p.Id == entry.PersonId && p.Enabled &&
                group.Members.Contains(p.Id, StringComparer.Ordinal) && p.Devices.Any(d =>
                    d.Enabled && d.Fingerprint == entry.DeviceFingerprint && d.Certificate == encoded)) ||
            now.UtcDateTime < identity.NotBefore.ToUniversalTime() ||
            now.UtcDateTime >= identity.NotAfter.ToUniversalTime() ||
            entry.Policy.Revision > current.Checkpoint.Revision ||
            entry.Policy.Revision == current.Checkpoint.Revision && entry.Policy != current.Checkpoint ||
            entry.Time > now.AddMinutes(5))
            throw new CryptographicException("Audit-Meldung passt nicht zum aktuell authentifizierten Mitglied.");
        var hash = KeyLibraryAuditSync.Digest(frozen);
        var path = Path.Combine(Path.GetFullPath(directory), entry.EventId.ToString("N") + ".json");
        if (HasArchive(directory) && (Directory.Exists(path) || File.Exists(path) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
            throw new InvalidDataException("Reguläre Audit-Datei erforderlich.");
        var receipt = new KeyLibraryAuditReceipt(entry.EventId, hash, now);
        var accepted = new AcceptedKeyLibraryAudit(receipt, frozen, identity.RawData, current.Checkpoint);
        var bytes = KeyLibrarySyncWire.Write(accepted);
        if (bytes.Length > 64 * 1024) throw new InvalidDataException("Audit-Datensatz zu groß.");
        try
        {
            ConcurrentFileWriter.Write(path, FileRevision.Missing, temporary =>
            {
                using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(bytes); stream.Flush(true);
            });
            return receipt;
        }
        catch (ConcurrentFileChangeException)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var old = KeyLibrarySyncWire.ReadAsync<AcceptedKeyLibraryAudit>(stream, 64 * 1024).GetAwaiter().GetResult();
            _ = KeyLibraryAuditReview.ValidateRecord(old, libraryId);
            if (old.Receipt.EventId != entry.EventId || old.Receipt.PayloadSha256 != hash ||
                !old.Report.Payload.SequenceEqual(frozen.Payload) ||
                !old.DeviceCertificate.SequenceEqual(identity.RawData))
                throw;
            return old.Receipt;
        }
    }
    internal KeyLibraryAuditPage ReadPage(KeyLibraryAuditQuery query)
    {
        KeyLibraryAuditReview.Validate(query);
        // Cursor order is by stable event ID, not by untrusted client time.
        // Retain at most Limit+1 names even for a large audit directory.
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in RecordIds(directory))
        {
            if (string.CompareOrdinal(id, query.AfterId) <= 0) continue;
            names.Add(id);
            if (names.Count > query.Limit + 1) names.Remove(names.Max!);
        }
        var records = new List<AcceptedKeyLibraryAudit>();
        foreach (var id in names.Take(query.Limit))
        {
            using var stream = new FileStream(Path.Combine(directory, id + ".json"),
                FileMode.Open, FileAccess.Read, FileShare.Read);
            var record = KeyLibrarySyncWire.ReadAsync<AcceptedKeyLibraryAudit>(stream, 64 * 1024)
                .GetAwaiter().GetResult();
            if (KeyLibraryAuditReview.ValidateRecord(record, query.LibraryId).EventId.ToString("N") != id)
                throw new InvalidDataException("Audit-Datei stimmt nicht mit Ereignis-ID überein.");
            records.Add(record);
        }
        return new(records.ToArray(), names.Count > query.Limit ? records[^1].Receipt.EventId.ToString("N") : null);
    }
}
