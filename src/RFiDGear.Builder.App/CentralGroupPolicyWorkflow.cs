using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>Single Studio-side coordination boundary for a configured central
/// library. No server administration UI; no automatic policy publication.</summary>
internal static class CentralGroupPolicyWorkflow
{
    private const string JournalSuffix = ".policy-transition.bin";
    private const string MergeSuffix = ".merge-intent.bin";
    private static string DirectoryFor(Guid id) =>
        Path.GetDirectoryName(KeyLibraryVaultStore.DefaultPath(id, "keys"))!;
    internal static WorkspaceLease Acquire(Guid id) =>
        WorkspaceLease.Acquire(DirectoryFor(id), "Schlüsselbibliothek und Gruppenverwaltung");

    private static WindowsGroupTrustProtection Protection(Guid id) => new(id, syncState: true);

    internal static KeyLibrarySyncEndpoint? Endpoint(Guid id) =>
        new KeyLibrarySyncEndpointStore(KeyLibrarySyncEndpointStore.DefaultPath(id), id,
            Protection(id)).Load();

    private static CentralKeyLibraryCursorStore Cursor(Guid id) =>
        new(CentralKeyLibraryCursorStore.DefaultPath(id), id, Protection(id));

    private static KeyLibraryPolicyTransitionJournal Journal(Guid id, string group) =>
        new(Path.Combine(DirectoryFor(id), group + JournalSuffix), id,
            KeyLibraryVaultStore.DefaultPath(id, group),
            new WindowsGroupTrustProtection(id, policyTransition: true));

    private static IEnumerable<string> JournalPaths(Guid id, string suffix)
    {
        var directory = DirectoryFor(id);
        FileAttributes attributes;
        try { attributes = File.GetAttributes(directory); }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Der Abgleichordner ist kein reguläres Verzeichnis.");
        return Directory.EnumerateFileSystemEntries(directory, "*" + suffix);
    }

    internal static KeyLibraryPolicyTransitionJournal? Pending(Guid id)
    {
        KeyLibraryPolicyTransitionJournal? pending = null;
        foreach (var path in JournalPaths(id, JournalSuffix))
        {
            var group = Path.GetFileName(path)[..^JournalSuffix.Length];
            var journal = Journal(id, group);
            if (!journal.HasPending) continue;
            if (pending is not null || journal.PendingExpected?.GroupId != group)
                throw new InvalidDataException("Mehrere ausstehende Richtlinienwechsel; keine automatische Übernahme.");
            pending = journal;
        }
        return pending;
    }

    private static KeyLibraryMergeJournal MergeJournal(Guid id, string group)
    {
        var vault = KeyLibraryVaultStore.DefaultPath(id, group);
        return new(Path.Combine(DirectoryFor(id), group + MergeSuffix), id, vault,
            new WindowsGroupTrustProtection(id, mergeJournal: true));
    }

    internal static KeyLibraryMergeJournal? PendingMerge(Guid id)
    {
        KeyLibraryMergeJournal? pending = null;
        foreach (var path in JournalPaths(id, MergeSuffix))
        {
            var group = Path.GetFileName(path)[..^MergeSuffix.Length];
            var journal = MergeJournal(id, group);
            if (!journal.HasPending) continue;
            if (pending is not null || journal.PendingExpected?.GroupId != group)
                throw new InvalidDataException("Mehrdeutiger Zusammenführungsauftrag; keine automatische Übernahme.");
            pending = journal;
        }
        return pending;
    }

    // Only the existing administration window may call these with the common
    // library lease held. Endpoint and exact personal device remain pinned.
    internal static void StageMergeUnderLease(Guid id, OfflineGroupTrustStore trust,
        OfflineGroupAdministrationStore administration, X509Certificate2 member,
        IEnumerable<KeyLibraryDisasterSource> sources, CentralKeyLibraryHead expected,
        Guid baseSourceId, string previewHash, bool confirmed, KeyLibrarySyncEndpoint endpoint,
        IEnumerable<KeyLibraryMergeDecision>? decisions = null,
        CentralKeyLibraryHead? historicalBase = null)
    {
        RequireNoPending(id);
        if (Endpoint(id) != endpoint) throw new ConcurrentFileChangeException("Zentralverbindung der Zusammenführung");
        MergeJournal(id, expected.GroupId).Stage(trust, administration, Cursor(id),
            Journal(id, expected.GroupId), expected.GroupId, member, DateTimeOffset.UtcNow,
            sources, expected, baseSourceId, previewHash, confirmed, endpoint, decisions, historicalBase);
    }

    internal static async Task<CentralKeyLibraryHead> ResumeMergeUnderLeaseAsync(Guid id, string group,
        OfflineGroupTrustStore trust, OfflineGroupAdministrationStore administration,
        IEnumerable<X509Certificate2> identities, CancellationToken cancellationToken = default)
    {
        RequireNoPolicyPending(id);
        var journal = PendingMerge(id) ?? throw new InvalidOperationException("Kein ausstehender Zusammenführungsauftrag.");
        if (journal.PendingExpected?.GroupId != group)
            throw new InvalidOperationException("Bitte die Gruppe des ausstehenden Zusammenführungsauftrags wählen.");
        var endpoint = Endpoint(id) ?? throw new InvalidOperationException("Bestätigte Zentralverbindung fehlt.");
        var fingerprint = journal.PendingDeviceFingerprint;
        var certificate = identities.FirstOrDefault(c => c.HasPrivateKey &&
            CertificateVaultService.Fingerprint(c) == fingerprint)
            ?? throw new CryptographicException("Ursprünglich bestätigter persönlicher Zugang fehlt.");
        using var transport = new KeyLibraryHttpsTransport(new Uri(endpoint.HttpsOrigin), id,
            endpoint.ServerCertificateSha256, certificate);
        return await journal.ResumeAsync(transport, trust, administration, Cursor(id),
            Journal(id, group), certificate, cancellationToken, endpoint);
    }

    internal static void RequireNoPending(Guid id)
    {
        RequireNoPolicyPending(id);
        if (PendingMerge(id) is not null)
            throw new InvalidOperationException("Ein Zusammenführungsauftrag ist ausstehend. Bitte in der Schlüsselverwaltung zuerst fortsetzen.");
    }

    internal static void RequireNoPolicyPending(Guid id)
    {
        if (Pending(id) is not null)
            throw new InvalidOperationException("Ein zentraler Berechtigungswechsel ist ausstehend. Bitte in der Hauptverwaltung zuerst fortsetzen.");
    }

    // Other policy mutation paths must not silently bypass central authority
    // while they have not been integrated into the staged operation.
    internal static void RequireOfflinePolicyEdit(Guid id)
    {
        RequireNoPending(id);
        if (Endpoint(id) is not null)
            throw new InvalidOperationException("Bei eingerichteter Zentrale ist diese spezielle Änderung noch nicht freigegeben. Personen und Gruppen über ‚Änderungen signiert speichern‘ zentral ändern.");
    }

    // Caller holds the library lease through catalog loading. Member sync
    // must not use the private administrator store or submit policy changes.
    internal static async Task<string> RefreshMemberAsync(Guid id, string group,
        OfflineGroupTrustStore trust, IEnumerable<X509Certificate2> identities,
        bool allowPolicyAdoption = true, CancellationToken cancellationToken = default)
    {
        if (PendingMerge(id) is not null)
            throw new InvalidOperationException("Ausstehenden Zusammenführungsauftrag zuerst in der Schlüsselverwaltung abschließen.");
        var pending = Pending(id);
        if (pending is not null && (!pending.IsReceiveOnly ||
            pending.PendingExpected?.GroupId != group))
            throw new InvalidOperationException("Ausstehenden Verwaltungsauftrag zuerst in der Hauptverwaltung abschließen.");
        var endpoint = Endpoint(id);
        if (endpoint is null)
        {
            RequireNoPending(id);
            return "Offline · keine Zentrale konfiguriert";
        }
        var current = trust.LoadOffline().Policy;
        var vaultPath = KeyLibraryVaultStore.DefaultPath(id, group);
        // One trust checkpoint covers the entire local library. Do not
        // advance it while another local group Vault has not been coordinated.
        if (Directory.Exists(DirectoryFor(id)) &&
            Directory.EnumerateFiles(DirectoryFor(id), "*.key-library.vault.json")
                .Any(p => !string.Equals(Path.GetFullPath(p), vaultPath, StringComparison.OrdinalIgnoreCase)))
            allowPolicyAdoption = false;
        var certificate = pending is null
            ? SelectRetained(identities, current, current, group)
            : SelectRetained(identities,
                GroupEnrollmentPackages.Validate(pending.PendingPreviousEnrollment!).Policy,
                GroupEnrollmentPackages.Validate(pending.PendingEnrollment!).Policy, group,
                fingerprint: pending.PendingDeviceFingerprint);
        try
        {
            using var transport = new KeyLibraryHttpsTransport(new Uri(endpoint.HttpsOrigin), id,
                endpoint.ServerCertificateSha256, certificate);
            var result = await KeyLibraryAutomaticSync.SynchronizeMemberAsync(transport,
                vaultPath, trust, Cursor(id),
                Journal(id, group), group, certificate, cancellationToken, allowPolicyAdoption);
            if (result.Outcome is not (KeyLibrarySyncOutcome.InSync or KeyLibrarySyncOutcome.Downloaded or
                KeyLibrarySyncOutcome.PolicyDownloaded))
                throw new InvalidOperationException("Zentraler Schlüsselbestand nicht abgeglichen: " + result.Outcome);
            var audit = await KeyLibraryAuditWorkflow.FlushAsync(id, transport, certificate, cancellationToken);
            return $"Zentral bestätigt · Katalog {result.Central.CatalogRevision} · Gruppenstand {result.Central.Policy.Revision}" + audit;
        }
        catch (KeyLibraryCentralUnavailableException)
        {
            RequireNoPending(id);
            return "Offline · Zentrale nicht erreichbar. Es gilt der bisherige lokale Stand.";
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(
                "Die Zentrale hat die Verbindung oder den Abgleich nicht bestätigt. Bitte Server-Fingerabdruck und Gerätefreigabe prüfen. Kein automatischer Wechsel zum Offline-Stand.", ex);
        }
    }

    internal static void RequireReviewedHead(CentralKeyLibraryHead reviewed, CentralKeyLibraryHead baseline)
    {
        if (reviewed != baseline)
            throw new InvalidOperationException("Seit der Vorschau wurde die Schlüsselbibliothek geändert. Bitte den neuen Stand und die Kundenfreigaben erneut prüfen.");
    }

    internal static async Task<CentralKeyLibraryHead> SaveAsync(Guid id,
        OfflineGroupAdministrationStore administration, OfflineGroupTrustStore trust,
        OfflineGroupPolicy proposed, KeyLibrarySyncEndpoint endpoint,
        CancellationToken cancellationToken = default, GroupPolicyCheckpoint? expectedPolicy = null,
        CentralKeyLibraryHead? reviewedHead = null)
    {
        using var lease = Acquire(id);
        RequireNoPending(id);
        if (Endpoint(id) != endpoint)
            throw new InvalidOperationException("Zentralverbindung wurde geändert.");
        var current = trust.LoadOffline();
        administration.RequireLocalAuthority(trust);
        if (expectedPolicy is not null && current.Checkpoint != expectedPolicy)
            throw new InvalidOperationException("Verwaltungsstand wurde seit der Vorschau geändert. Bitte neu laden.");
        if (current.Policy.Version != 2 || proposed.Version != 2 ||
            proposed.LibraryId != id || proposed.Revision != checked(current.Policy.Revision + 1))
            throw new InvalidOperationException("Zentraler Wechsel benötigt einen aktuellen personenbasierten Gruppenstand.");
        var identities = WindowsVaultIdentityService.List().ToArray();
        try
        {
            var cursor = Cursor(id);
            var baseline = cursor.ReadReconciledHead() ??
                throw new InvalidOperationException("Bitte die Schlüsselbibliothek zuerst vollständig zentral abgleichen.");
            if (reviewedHead is not null) RequireReviewedHead(reviewedHead, baseline);
            var identity = SelectRetained(identities.Select(i => i.Certificate), current.Policy,
                proposed, baseline.GroupId, requireFull: true);
            using var transport = new KeyLibraryHttpsTransport(new Uri(endpoint.HttpsOrigin), id,
                endpoint.ServerCertificateSha256, identity);
            var head = await transport.ReadHeadAsync(cancellationToken);
            if (head != baseline || head.LibraryId != id || head.Policy != current.Checkpoint ||
                head.CentralRevision < 1)
                throw new InvalidOperationException("Zentrale hat nicht den zuletzt abgeglichenen Gruppenstand. Bitte zuerst die Schlüsselbibliothek abgleichen.");
            var vaultPath = KeyLibraryVaultStore.DefaultPath(id, head.GroupId);
            if (Directory.Exists(DirectoryFor(id)) &&
                Directory.EnumerateFiles(DirectoryFor(id), "*.key-library.vault.json")
                    .Any(p => !string.Equals(Path.GetFullPath(p), vaultPath, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Weitere lokale Gruppenbibliotheken vorhanden. Ein gemeinsamer Empfängerwechsel für mehrere Vaults ist noch nicht freigegeben.");
            var local = ConcurrentFileWriter.Capture(vaultPath);
            if (!cursor.HasUploadBase(head) || !cursor.HasUnchangedLocalBase(local) ||
                local.Sha256 != head.CiphertextSha256)
                throw new InvalidOperationException("Bitte Schlüsselbibliothek zuerst mit der Zentrale vollständig abgleichen. Keine Offline-Änderung wird überschrieben.");
            var prior = await transport.DownloadAsync(KeyLibraryDownloadAuthorization.Sign(
                head, identity, DateTimeOffset.UtcNow), cancellationToken);
            var transition = administration.PrepareKeyLibraryPolicyTransition(trust, head,
                prior, identity, DateTimeOffset.UtcNow, true, proposed);
            var journal = Journal(id, head.GroupId);
            if (Endpoint(id) != endpoint) throw new ConcurrentFileChangeException("Zentralverbindung des Richtlinienwechsels");
            journal.Stage(trust, cursor, head, transition, identity, true, endpoint);
            return await journal.ResumeAsync(transport, trust, cursor, identity,
                cancellationToken, administration);
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
    }

    internal static async Task<CentralKeyLibraryHead> ResumeAsync(Guid id,
        OfflineGroupAdministrationStore administration, OfflineGroupTrustStore trust,
        CancellationToken cancellationToken = default)
    {
        using var lease = Acquire(id);
        if (PendingMerge(id) is not null)
            throw new InvalidOperationException("Zusammenführung und Richtlinienwechsel dürfen nicht parallel fortgesetzt werden.");
        var journal = Pending(id) ?? throw new InvalidOperationException("Kein ausstehender Berechtigungswechsel.");
        var endpoint = Endpoint(id) ?? throw new InvalidOperationException("Bestätigte Zentralverbindung fehlt.");
        var previous = GroupEnrollmentPackages.Validate(journal.PendingPreviousEnrollment!).Policy;
        var next = GroupEnrollmentPackages.Validate(journal.PendingEnrollment!).Policy;
        var group = journal.PendingExpected!.GroupId;
        var identities = WindowsVaultIdentityService.List().ToArray();
        try
        {
            var identity = SelectRetained(identities.Select(i => i.Certificate), previous, next, group,
                requireFull: !journal.IsReceiveOnly, fingerprint: journal.PendingDeviceFingerprint);
            using var transport = new KeyLibraryHttpsTransport(new Uri(endpoint.HttpsOrigin), id,
                endpoint.ServerCertificateSha256, identity);
            return await journal.ResumeAsync(transport, trust, Cursor(id), identity,
                cancellationToken, administration);
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
    }

    private static X509Certificate2 SelectRetained(IEnumerable<X509Certificate2> identities,
        OfflineGroupPolicy previous, OfflineGroupPolicy next, string group, bool requireFull = false,
        string? fingerprint = null) =>
        identities.FirstOrDefault(c => c.HasPrivateKey &&
            (fingerprint is null || CertificateVaultService.Fingerprint(c) == fingerprint) && IsMember(previous, group, c) &&
            IsMember(next, group, c) && (!requireFull ||
                (HasFullScope(previous, c) && HasFullScope(next, c)))) ??
        throw new CryptographicException("Ein auf diesem Arbeitsplatz verfügbarer persönlicher Zugang muss in beiden Gruppenständen berechtigt bleiben.");

    private static bool HasFullScope(OfflineGroupPolicy policy, X509Certificate2 cert) =>
        !policy.CustomerScopesEnabled || policy.People.Any(p => p.Enabled && p.AllKeyLibraryCustomers &&
            p.Devices.Any(d => d.Enabled && d.Fingerprint == CertificateVaultService.Fingerprint(cert)));

    private static bool IsMember(OfflineGroupPolicy policy, string group, X509Certificate2 cert)
    {
        var selected = policy.Groups.SingleOrDefault(g => g.Id == group);
        if (selected is null || DateTime.UtcNow < cert.NotBefore.ToUniversalTime() ||
            DateTime.UtcNow >= cert.NotAfter.ToUniversalTime()) return false;
        var fingerprint = CertificateVaultService.Fingerprint(cert);
        return policy.People.Where(p => p.Enabled && selected.Members.Contains(p.Id, StringComparer.Ordinal))
            .SelectMany(p => p.Devices).Any(d => d.Enabled && d.Fingerprint == fingerprint &&
                d.Certificate == Convert.ToBase64String(cert.RawData));
    }
}
