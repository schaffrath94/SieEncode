using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

/// <summary>One temporary, signed library for the fixed lab project. No host identities or user keystore.</summary>
internal sealed class OfficialBridgeVaultLab : IDisposable
{
    private const string Group = "reader";
    private readonly RSA administrator = RSA.Create(3072);
    private readonly RSA member = RSA.Create(3072);
    private readonly X509Certificate2 device;
    private readonly OfflineGroupTrustStore trust;
    private readonly OfflineGroupPolicy policy;
    private readonly ProjectKeyLibrarySessionBasis basis;
    private readonly string path;
    private readonly Dictionary<string, byte[]> selected = new(StringComparer.Ordinal);
    internal bool RefusedAfterUpdate { get; private set; }
    internal OfficialBridgeCheckPlan Plan { get; }
    internal OfficialProjectFixture? Coding { get; }
    private readonly CodingSessionService validator = new();
    private PreparedCodingSession? preparation;

    internal OfficialBridgeVaultLab(string directory, bool multiple = false, bool extension = false,
        bool different = false, bool transportCardOnly = false, TaskShellLibrary? codingShells = null)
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

        var (draft, profiles) = codingShells is null
            ? MetadataDraft(multiple, extension, different)
            : OfficialProjectFixture.Draft("DF_KEY_AES", extension, coding: true, multiple: multiple);
        var entries = new List<KeyLibraryEntry>();
        var secrets = new List<KeyLibrarySecret>();
        var bindings = new List<ProjectKeyLibraryBinding>();
        foreach (var (slot, algorithm) in ProjectKeyLibraryResolution.RequiredSlots(draft, profiles))
        {
            var id = Guid.NewGuid();
            var address = new KeyLibraryAddress(id, 1);
            entries.Add(new(customer, id, 1, slot, algorithm, slot, "Lab", KeyLibraryContracts.Active));
            var random = RandomNumberGenerator.GetBytes(algorithm == "DF_KEY_3K3DES" ? 24 : 16);
            try { secrets.Add(new(address, Convert.ToHexString(random))); }
            finally { CryptographicOperations.ZeroMemory(random); }
            bindings.Add(new(slot, address));
        }
        var snapshot = new KeyLibrarySnapshot(library, 1, entries.ToArray());
        var payload = new KeyLibraryVaultPayload(snapshot, secrets.ToArray());
        var authorization = KeyLibraryMutationAuthorization.Sign(KeyLibraryMutationAuthorization.Prepare(
            "create", library, Group, trust.LoadOffline().Checkpoint, FileRevision.Missing, payload), administrator);
        KeyLibraryVaultStore.Create(path, payload, trust, Group, [device], now, authorization);
        ProfileBindingService.BindCurrent(draft, profiles);
        var bound = ProjectKeyLibraryResolution.Bind(draft, profiles, snapshot, customer, bindings);
        ProfileBindingService.EnsureBuildCompatible(bound, profiles);
        Plan = transportCardOnly ? OfficialBridgeCheckPlan.CreateCardAuthentication(bound.Transport.PiccKey.Type).ForApprovedCard()
            : OfficialBridgeCheckPlan.CreateForBoundProject(profiles, bound);

        var opened = ProjectKeyLibrarySession.Resolve(bound, profiles, path, trust, Group, device, now);
        basis = opened.Basis;
        if (codingShells is not null)
        {
            Coding = new OfficialProjectFixture(codingShells, (opened.Hydrated, profiles), bound);
            var stored = File.ReadAllText(Coding.Source);
            if (secrets.Any(secret => stored.Contains(secret.HexValue, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Test project contains material from the library.");
            var storedProject = ProjectJson.Load(Coding.Source);
            ProjectKeyLibraryResolution.EnsureSafeStoredProject(storedProject);
            if (storedProject.Project.KeyLibrary?.LibraryId != library ||
                storedProject.Project.KeyLibrary.Bindings.Length != bindings.Count)
                throw new InvalidDataException("Test project lost its versioned references.");
        }
        var encrypted = File.ReadAllText(path);
        var projection = string.Concat(Plan.Project.Tasks.Select(task => task.ToString()));
        if (secrets.Any(s => encrypted.Contains(s.HexValue, StringComparison.OrdinalIgnoreCase) ||
                projection.Contains(s.HexValue, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Exposed test material.");
        // A separate plan selects a single lab PICC transport binding. Never mix that
        // with productive application slots or include existing apps in an extension.
        foreach (var group in Plan.Checks.GroupBy(check => check.ApplicationId))
        {
            if (transportCardOnly != (group.Key == "000000") ||
                transportCardOnly && group.Single().TaskType != "AuthenticateApplication") throw new InvalidDataException();
            var slot = transportCardOnly ? ProjectKeyLibraryResolution.TransportPicc :
                ProjectKeyLibraryResolution.ProductiveApplication(group.Key, OfficialBridgeCheckPlan.KeyNumber);
            var address = bindings.Single(b => b.Slot == slot).Key;
            var expected = entries.Single(e => e.KeyId == address.KeyId && e.Version == address.Version);
            var hex = transportCardOnly ? opened.Hydrated.Transport.PiccKey.Value :
                opened.Hydrated.Productive.ApplicationKeys[group.Key][OfficialBridgeCheckPlan.KeyNumber];
            if (group.Any(check => check.Algorithm != expected.KeyType) ||
                hex != secrets.Single(s => s.Key == address).HexValue)
                throw new InvalidDataException("Incorrect test material.");
            selected.Add(group.Key, Convert.FromHexString(hex));
        }
    }

    private static (ProjectDefinition Project, ProfileLibrary Profiles) MetadataDraft(bool multiple, bool extension, bool different)
    {
        var second = OfficialBridgeLab.Application();
        second.Id = "040506";
        var extra = OfficialBridgeLab.Application().Files.Single();
        extra.Id = 7;
        if (different) extra.Size = 81;
        second.Files.Add(extra);
        var third = OfficialBridgeLab.Application();
        third.Id = "0A0B0C";
        third.KeyType = "DF_KEY_3K3DES";
        var last = OfficialBridgeLab.Application();
        last.Id = "000003";
        last.KeyType = "DF_KEY_DES";
        var profiles = ProfileLibrary.FromProfiles([new ProfileDefinition
        {
            Profile = new() { Id = "base", Kind = "base", Name = "Lab" },
            Applications = [OfficialBridgeLab.Application()]
        }, new ProfileDefinition
        {
            Profile = new() { Id = "extra", Kind = "customer", Name = "Lab additions" },
            Applications = [second, third, last]
        }]);
        var draft = new ProjectDefinition
        {
            Project = new() { Id = Guid.NewGuid(), Name = "Lab", Build = ["Mastering", "Coding"] },
            Profiles = new() { Base = "base", Customers = multiple ? ["extra"] : [] }
        };
        if (extension) draft.Project.CardMode = CardOperationMode.ExtendExisting;
        draft.Productive.PiccKey.Type = draft.Transport.PiccKey.Type = "DF_KEY_AES";
        return (draft, profiles);
    }

    private bool updated;

    // A legitimate, newly signed library revision also ends a pinned operation,
    // even if the selected key values did not change.
    internal void AdvanceLibrary()
    {
        if (Coding is null || updated) throw new InvalidOperationException();
        var current = KeyLibraryVaultStore.OpenEncrypted(File.ReadAllBytes(path), trust, Group, [device]);
        var next = current with { Catalog = current.Catalog with { Revision = checked(current.Catalog.Revision + 1) } };
        var authorization = KeyLibraryMutationAuthorization.Sign(KeyLibraryMutationAuthorization.Prepare(
            "update", basis.LibraryId, Group, basis.Policy, basis.VaultFile, next), administrator);
        var revision = KeyLibraryVaultStore.Update(path, next, trust, Group, [device], basis.VaultFile,
            DateTimeOffset.UtcNow, authorization);
        if (!revision.Exists || revision == basis.VaultFile ||
            KeyLibraryVaultStore.OpenEncrypted(File.ReadAllBytes(path), trust, Group, [device]).Catalog.Revision != next.Catalog.Revision)
            throw new InvalidOperationException("Synthetic library update was not committed.");
        updated = true;
    }

    internal void Revoke()
    {
        var update = policy with { Revision = 2, Groups = [policy.Groups.Single() with { Members = [] }] };
        trust.AcceptUpdate(OfflineGroupPolicyService.Sign(update, administrator));
        updated = true;
    }

    internal void BindPreparation(PreparedCodingSession value)
    {
        if (preparation is not null || Coding?.Session is null || !ReferenceEquals(value.Owner, Coding.Session))
            throw new InvalidDataException("Mismatched lab preparation.");
        validator.EnsurePreparedPayloads(value);
        preparation = value;
    }

    internal bool CanApprove()
    {
        if (RefusedAfterUpdate) return false;
        try
        {
            if (preparation is not null) validator.EnsurePreparedPayloads(preparation);
            else if (Coding is not null && Coding.Session?.CheckCurrent().Status != "OK")
                throw new InvalidDataException("Stale lab project.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException)
        {
            RefusedAfterUpdate = true;
            return false;
        }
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
        if (RefusedAfterUpdate || !Plan.Checks.Contains(check) || !Plan.MatchesGeneratedProject(Plan.Project) ||
            !selected.TryGetValue(check.ApplicationId, out var value) || destination.Length != value.Length) return false;
        if (revoke) Revoke();
        if (!CanApprove()) return false;
        value.CopyTo(destination, 0);
        return true;
    }

    public void Dispose()
    {
        foreach (var value in selected.Values) CryptographicOperations.ZeroMemory(value);
        selected.Clear();
        Coding?.Dispose();
        device.Dispose();
        member.Dispose();
        administrator.Dispose();
    }
}
