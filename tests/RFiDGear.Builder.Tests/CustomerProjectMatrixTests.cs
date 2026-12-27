using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;

internal static class CustomerProjectMatrixTests
{
    // Reuse the eight ephemeral identities and the separate recovery certificate, never their trust stores.
    public static void Verify(string root, OfflineGroupPolicy template, RSA authority,
        IReadOnlyList<X509Certificate2> devices, DateTimeOffset now)
    {
        const string group = "lokal";
        var customers = new[] { "A", "B", "C", "D" }
            .Select(name => new KeyLibraryCustomer(Guid.NewGuid(), name)).ToArray();
        // Customer grants are explicit, independent of the three overlapping vault groups.
        string[] grants = ["AC", "AC", "ABC", "AB", "AB", "AC", "AC", "ABC"];
        using var ownerKey = RSA.Create(3072);
        using var owner = new CertificateRequest("CN=Synthetic library owner", ownerKey,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        var full = new OfflineVaultPerson("owner", "Owner", true,
            [new("Owner", CertificateVaultService.Fingerprint(owner), Convert.ToBase64String(owner.RawData), true)])
            { AllKeyLibraryCustomers = true };
        var policy = template with
        {
            LibraryId = Guid.NewGuid(), CustomerScopesEnabled = true,
            People = template.People.Select((person, i) => person with
            {
                KeyLibraryCustomers = customers.Where(c => grants[i].Contains(c.Name, StringComparison.Ordinal))
                    .Select(c => c.CustomerId).ToArray()
            }).Append(full).ToArray(),
            Groups = template.Groups.Select(g => g.Id == group ? g with { Members = [.. g.Members, full.Id] } : g).ToArray()
        };
        var publicKey = authority.ExportSubjectPublicKeyInfo();
        var enrollment = new GroupEnrollmentPackage(GroupEnrollmentPackages.Format, 1, policy.LibraryId,
            publicKey, OfflineGroupPolicyService.Sign(policy, authority));
        var profiles = ProfileLibrary.FromProfiles([new ProfileDefinition
        {
            Profile = new ProfileMetadata { Id = "base", Kind = "base", Name = "Synthetic" },
            Applications = [new ApplicationDefinition { Id = "A1B2C3", Name = "First", KeyType = "DF_KEY_AES", KeyCount = 1 },
                new ApplicationDefinition { Id = "D4E5F6", Name = "Second", KeyType = "DF_KEY_AES", KeyCount = 1 }]
        }]);
        var slots = ProjectKeyLibraryResolution.RequiredSlots(ProjectDraftFactory.Create(profiles), profiles);
        var entries = (from c in customers from slot in slots
            select new KeyLibraryEntry(c.CustomerId, Guid.NewGuid(), 1, slot.Key, slot.Value,
                slot.Key, "Synthetic", KeyLibraryContracts.Active)).ToArray();
        var catalog = new KeyLibrarySnapshot(policy.LibraryId, 1, entries) { Customers = customers };
        var secrets = entries.ToDictionary(k => new KeyLibraryAddress(k.KeyId, k.Version),
            _ => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
        var payload = new KeyLibraryVaultPayload(catalog, secrets.Select(s => new KeyLibrarySecret(s.Key, s.Value)).ToArray());
        var path = Path.Combine(root, "matrix-library.json");
        var signed = ScopedKeyLibraryVault.Protect(payload, enrollment, authority, group, now);
        File.WriteAllBytes(path, KeyLibrarySyncWire.Write(signed));
        var original = ConcurrentFileWriter.Capture(path);

        // Independent expected outcomes. D is reserved for the full member, even for people in all groups.
        (string Name, int Primary, int Second, int[] Allowed)[] cases =
        [
            ("A", 0, 0, [1, 2, 3, 4, 5, 6, 7, 8]), ("B", 1, 1, [3, 4, 5, 8]),
            ("C", 2, 2, [1, 2, 3, 6, 7, 8]), ("D", 3, 3, []), ("BC", 1, 2, [3, 8])
        ];
        var secondSlot = ProjectKeyLibraryResolution.ProductiveApplication("D4E5F6", 0);
        foreach (var test in cases)
        {
            var primary = customers[test.Primary].CustomerId;
            var bindings = slots.Keys.Select(slot =>
            {
                var customer = slot == secondSlot ? customers[test.Second].CustomerId : primary;
                var entry = entries.Single(k => k.CustomerId == customer && k.Purpose == slot);
                return new ProjectKeyLibraryBinding(slot, new(entry.KeyId, entry.Version), customer == primary ? null : customer);
            });
            var project = ProjectKeyLibraryResolution.Bind(ProjectDraftFactory.Create(profiles, test.Name),
                profiles, catalog, primary, bindings);
            ProjectJson.Save(Path.Combine(root, test.Name + ".json"), project);
        }
        foreach (var (device, index) in devices.Append(owner).Select((device, index) => (device, index)))
        {
            var trust = new OfflineGroupTrustStore(Path.Combine(root, "library-" + index, "trust.bin"),
                policy.LibraryId, new OfflineGroupTrustTests.TestProtection());
            trust.Enroll(publicKey, OfflineGroupTrustStore.AdministratorFingerprint(publicKey), enrollment.Policy);
            var person = index + 1;
            var isOwner = device == owner;
            if (index != 8) // Recovery must never stand in for a personal project session.
            {
                var actor = KeyLibraryDisclosure.RequireMember(trust.LoadOffline(), group, device, now);
                var visible = KeyLibraryVaultStore.Load(path, trust, group, [device]);
                var expected = cases.Where(t => t.Primary == t.Second && (isOwner || t.Allowed.Contains(person)))
                    .Select(t => customers[t.Primary].CustomerId).ToHashSet();
                var addresses = entries.Where(k => expected.Contains(k.CustomerId)).Select(k => new KeyLibraryAddress(k.KeyId, k.Version));
                if (actor.CanView || actor.CanCopy || !expected.SetEquals(visible.Catalog.Customers.Select(c => c.CustomerId)) ||
                    !addresses.ToHashSet().SetEquals(visible.Secrets.Select(s => s.Key)))
                    throw new Exception($"Unexpected catalog scope or disclosure rights for identity {person}.");
            }
            foreach (var test in cases)
            {
                var project = ProjectJson.Load(Path.Combine(root, test.Name + ".json"));
                var allowed = isOwner || test.Allowed.Contains(person);
                var binding = project.Project.KeyLibrary!;
                var expectedCustomers = new[] { customers[test.Primary].CustomerId, customers[test.Second].CustomerId };
                try
                {
                    var (hydrated, basis) = ProjectKeyLibrarySession.Resolve(project, profiles, path, trust, group, device, now);
                    if (!allowed || !expectedCustomers.ToHashSet().SetEquals(basis.Customers) ||
                        basis.DeviceFingerprint != CertificateVaultService.Fingerprint(device) ||
                        hydrated.Productive.ApplicationKeys["D4E5F6"].Single() != secrets[binding.Bindings.Single(b => b.Slot == secondSlot).Key])
                        throw new Exception($"Unexpected project access or binding for identity {person}, project {test.Name}.");
                }
                catch (CryptographicException) when (!allowed) { }
                ProjectKeyLibraryResolution.EnsureSafeStoredProject(project);
            }
        }
        if (ConcurrentFileWriter.Capture(path) != original) throw new Exception("Reading a project modified its library.");
    }
}
