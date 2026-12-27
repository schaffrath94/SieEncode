using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

/// <summary>One temporary, signed library for the fixed lab project. No host identities or user keystore.</summary>
internal sealed class OfficialBridgeVaultLab : IDisposable
{
    private const string Group = "reader";
    private const string Slot = "productive/application/010203/0";
    private readonly RSA administrator = RSA.Create(3072);
    private readonly RSA member = RSA.Create(3072);
    private readonly X509Certificate2 device;
    private readonly OfflineGroupTrustStore trust;
    private readonly OfflineGroupPolicy policy;
    private readonly ProjectKeyLibrarySessionBasis basis;
    private readonly string path;
    private readonly byte[] selected;
    internal bool RefusedAfterUpdate { get; private set; }
    internal OfficialBridgeCheckPlan Plan { get; }

    internal OfficialBridgeVaultLab(string directory)
    {
        var now = DateTimeOffset.UtcNow;
        device = new CertificateRequest("CN=Synthetic Read Lab", member, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        using var recoveryKey = RSA.Create(3072);
        using var recovery = new CertificateRequest("CN=Synthetic Read Recovery", recoveryKey, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        static OfflineVaultDevice Public(X509Certificate2 certificate) => new(certificate.Subject,
            CertificateVaultService.Fingerprint(certificate), Convert.ToBase64String(certificate.RawData), true);
        var library = Guid.NewGuid();
        var customer = Guid.NewGuid();
        path = Path.Combine(directory, "lab.key-library.vault.json");
        trust = new OfflineGroupTrustStore(Path.Combine(directory, "trust.bin"), library,
            new OfflineGroupTrustTests.TestProtection());
        policy = new OfflineGroupPolicy(OfflineGroupPolicyService.Format, 2, library, 1,
            [new(Group, "Read", ["operator"])])
        {
            People = [new("operator", "Lab", true, [Public(device)])],
            RecoveryDevices = [Public(recovery)]
        };
        var authority = administrator.ExportSubjectPublicKeyInfo();
        trust.Enroll(authority, OfflineGroupTrustStore.AdministratorFingerprint(authority),
            OfflineGroupPolicyService.Sign(policy, administrator));

        var profiles = ProfileLibrary.FromProfiles([new ProfileDefinition
        {
            Profile = new() { Id = "base", Kind = "base", Name = "Lab" },
            Applications = [OfficialBridgeLab.Application()]
        }]);
        var draft = new ProjectDefinition
        {
            Project = new() { Id = Guid.NewGuid(), Name = "Lab", Build = ["Mastering", "Coding"] },
            Profiles = new() { Base = "base" }
        };
        draft.Productive.PiccKey.Type = draft.Transport.PiccKey.Type = "DF_KEY_AES";
        var entries = new List<KeyLibraryEntry>();
        var secrets = new List<KeyLibrarySecret>();
        var bindings = new List<ProjectKeyLibraryBinding>();
        foreach (var (slot, algorithm) in ProjectKeyLibraryResolution.RequiredSlots(draft, profiles))
        {
            var id = Guid.NewGuid();
            var address = new KeyLibraryAddress(id, 1);
            entries.Add(new(customer, id, 1, slot, algorithm, slot, "Lab", KeyLibraryContracts.Active));
            var random = RandomNumberGenerator.GetBytes(16);
            try { secrets.Add(new(address, Convert.ToHexString(random))); }
            finally { CryptographicOperations.ZeroMemory(random); }
            bindings.Add(new(slot, address));
        }
        var snapshot = new KeyLibrarySnapshot(library, 1, entries.ToArray());
        var payload = new KeyLibraryVaultPayload(snapshot, secrets.ToArray());
        var authorization = KeyLibraryMutationAuthorization.Sign(KeyLibraryMutationAuthorization.Prepare(
            "create", library, Group, trust.LoadOffline().Checkpoint, FileRevision.Missing, payload), administrator);
        KeyLibraryVaultStore.Create(path, payload, trust, Group, [device], now, authorization);
        var bound = ProjectKeyLibraryResolution.Bind(draft, profiles, snapshot, customer, bindings);
        var composition = profiles.Compose(bound.Profiles.Base, bound.Profiles.Customers);
        Plan = OfficialBridgeCheckPlan.Create(composition, bound).ForApprovedCard();

        var opened = ProjectKeyLibrarySession.Resolve(bound, profiles, path, trust, Group, device, now);
        basis = opened.Basis;
        var hex = opened.Hydrated.Productive.ApplicationKeys["010203"][0];
        var address0 = bindings.Single(b => b.Slot == Slot).Key;
        if (hex != secrets.Single(s => s.Key == address0).HexValue ||
            File.ReadAllText(path).Contains(hex, StringComparison.OrdinalIgnoreCase) ||
            Plan.Project.Tasks.Any(t => t.ToString().Contains(hex, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Incorrect or exposed test material.");
        selected = Convert.FromHexString(hex);
    }

    private bool updated;

    internal void Revoke()
    {
        var update = policy with { Revision = 2, Groups = [policy.Groups.Single() with { Members = [] }] };
        trust.AcceptUpdate(OfflineGroupPolicyService.Sign(update, administrator));
        updated = true;
    }

    internal bool CanApprove()
    {
        if (RefusedAfterUpdate) return false;
        try { ProjectKeyLibrarySession.RequireCurrent(basis, path, trust, device, DateTimeOffset.UtcNow); }
        catch (InvalidOperationException) when (updated)
        {
            RefusedAfterUpdate = true;
            return false;
        }
        if (updated) throw new InvalidOperationException("Stale session accepted.");
        return true;
    }

    internal bool Supply(OfficialBridgeCheck check, byte[] destination, bool revoke)
    {
        CryptographicOperations.ZeroMemory(destination);
        if (!Plan.Checks.Contains(check) || check.Algorithm != "DF_KEY_AES" || check.ApplicationId != "010203" ||
            destination.Length != selected.Length || RefusedAfterUpdate) return false;
        if (revoke) Revoke();
        if (!CanApprove()) return false;
        selected.CopyTo(destination, 0);
        return true;
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(selected);
        device.Dispose();
        member.Dispose();
        administrator.Dispose();
    }
}
