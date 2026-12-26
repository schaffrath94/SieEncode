using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RFiDGear.Builder.Core;

/// <summary>Key-free evidence of the exact locally authorized session basis.
/// Not proof of fresh online authorization or a hardware acceptance.</summary>
public sealed record ProjectKeyLibrarySessionBasis(Guid LibraryId, string GroupId,
    GroupPolicyCheckpoint Policy, FileRevision VaultFile, long CatalogRevision,
    string PersonId, string DeviceFingerprint, Guid[] Customers);

public static class ProjectKeyLibrarySession
{
    // Choose before contacting the service. One TLS identity must own the
    // resulting project session. A pending transfer retains its pinned device.
    public static X509Certificate2 SelectForSync(ProjectKeyLibrarySelection binding, VerifiedGroupPolicy policy,
        string group, IEnumerable<X509Certificate2> devices, string? pendingFingerprint, DateTimeOffset now)
    {
        if (binding.LibraryId != policy.Policy.LibraryId)
            throw new CryptographicException("Projekt gehört zu einer anderen Bibliothek.");
        var customers = RequiredCustomers(binding);
        X509Certificate2? member = null;
        foreach (var device in devices)
        {
            if (pendingFingerprint is not null && pendingFingerprint != CertificateVaultService.Fingerprint(device))
                continue;
            try
            {
                var actor = KeyLibraryDisclosure.RequireMember(policy, group, device, now);
                member ??= device;
                RequireCustomers(policy.Policy, actor.PersonId, customers);
                return device;
            }
            catch (CryptographicException) { }
        }
        // A newly signed policy may grant access. A partial member can only
        // request that refresh. Resolve always checks the resulting scope again.
        return member ?? throw new CryptographicException("Kein aktives persönliches Gerät für diesen Abgleich verfügbar.");
    }

    private static Guid[] RequiredCustomers(ProjectKeyLibrarySelection binding) =>
        binding.Bindings.Select(b => b.CustomerId ?? binding.CustomerId)
            .Append(binding.CustomerId).Distinct().OrderBy(id => id).ToArray();

    public static (ProjectDefinition Hydrated, ProjectKeyLibrarySessionBasis Basis) Resolve(
        ProjectDefinition project, ProfileLibrary profiles, string path,
        OfflineGroupTrustStore trust, string group, X509Certificate2 identity, DateTimeOffset now)
    {
        ProjectKeyLibraryResolution.EnsureSafeStoredProject(project);
        var binding = project.Project.KeyLibrary ??
            throw new InvalidOperationException("Projekt besitzt keine Bibliotheksbindung.");
        var policy = trust.LoadOffline();
        if (policy.Policy.LibraryId != binding.LibraryId)
            throw new CryptographicException("Projekt gehört zu einer anderen Bibliothek.");
        var actor = KeyLibraryDisclosure.RequireMember(policy, group, identity, now);
        var customers = RequiredCustomers(binding);
        RequireCustomers(policy.Policy, actor.PersonId, customers);
        var file = ConcurrentFileWriter.Capture(path);
        if (!file.Exists) throw new FileNotFoundException("Freigegebene lokale Schlüsselbibliothek fehlt.");
        var bytes = KeyLibraryVaultStore.ReadBytes(path);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != file.Sha256)
            throw new ConcurrentFileChangeException(path);
        if (!policy.Policy.CustomerScopesEnabled &&
            GroupVaultService.Read(bytes).Header.Policy != policy.Checkpoint)
            throw new CryptographicException("Bibliotheks-Vault und bestätigter Gruppenstand stimmen nicht überein.");
        var unlocked = KeyLibraryVaultStore.OpenEncrypted(bytes, trust, group, [identity]);
        var hydrated = ProjectKeyLibraryResolution.ResolveForBuild(project, profiles, unlocked);
        var basis = new ProjectKeyLibrarySessionBasis(binding.LibraryId, group, policy.Checkpoint,
            file, unlocked.Catalog.Revision, actor.PersonId, actor.DeviceFingerprint, customers);
        RequireCurrent(basis, path, trust, identity, now);
        return (hydrated, basis);
    }

    public static void RequireCurrent(ProjectKeyLibrarySessionBasis basis, string path,
        OfflineGroupTrustStore trust, X509Certificate2 identity, DateTimeOffset now)
    {
        var policy = trust.LoadOffline();
        if (policy.Policy.LibraryId != basis.LibraryId || policy.Checkpoint != basis.Policy ||
            ConcurrentFileWriter.Capture(path) != basis.VaultFile)
            throw new InvalidOperationException("Bibliotheksstand wurde geändert. Projekt erneut für eine lokale Sitzung öffnen.");
        var actor = KeyLibraryDisclosure.RequireMember(policy, basis.GroupId, identity, now);
        if (actor.PersonId != basis.PersonId || actor.DeviceFingerprint != basis.DeviceFingerprint)
            throw new CryptographicException("Persönlicher Sitzungszugang wurde geändert.");
        RequireCustomers(policy.Policy, actor.PersonId, basis.Customers);
    }

    private static void RequireCustomers(OfflineGroupPolicy policy, string personId, Guid[] customers)
    {
        if (!policy.CustomerScopesEnabled) return;
        var person = policy.People.Single(p => p.Id == personId);
        if (customers.Any(id => !OfflineGroupDirectory.CanDecryptCustomer(policy, person, id)))
            throw new CryptographicException("Nicht alle benötigten Kundenbereiche sind für dieselbe Person freigegeben.");
    }
}
