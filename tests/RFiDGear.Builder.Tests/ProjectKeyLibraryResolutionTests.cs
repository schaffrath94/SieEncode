using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using RFiDGear.Builder.Core;

internal static class ProjectKeyLibraryResolutionTests
{
    public static void Verify()
    {
        var customer = Guid.NewGuid();
        var otherCustomer = Guid.NewGuid();
        var libraryId = Guid.NewGuid();
        var profiles = ProfileLibrary.FromProfiles(
        [
            new ProfileDefinition
            {
                Profile = new ProfileMetadata { Id = "root", Kind = "base", Name = "Synthetic root" },
                Applications =
                [
                    new ApplicationDefinition { Id = "A1B2C3", Name = "Access", KeyType = "DF_KEY_AES", KeyCount = 2 },
                    new ApplicationDefinition { Id = "D4E5F6", Name = "Service", KeyType = "DF_KEY_3K3DES", KeyCount = 1 }
                ]
            }
        ]);
        var project = new ProjectDefinition
        {
            Project = new ProjectSection { Id = Guid.NewGuid(), Name = "Synthetic cards",
                Build = ["Mastering", "Coding"] },
            Profiles = new ProfileSelection { Base = "root" },
            Transport = new TransportConfiguration
            {
                KeySetId = "standard",
                PiccKey = new KeyReference { Type = "DF_KEY_AES", Value = new string('B', 32) },
                ApplicationKeys = new Dictionary<string, string>
                {
                    ["DF_KEY_AES"] = new string('B', 32),
                    ["DF_KEY_3K3DES"] = new string('B', 48)
                }
            },
            Productive = new ProductiveConfiguration
            {
                PiccKey = new KeyReference { Type = "DF_KEY_AES", Value = new string('B', 32) },
                ApplicationKeys = new Dictionary<string, List<string>>
                {
                    ["A1B2C3"] = [new string('B', 32), new string('B', 32)],
                    ["D4E5F6"] = [new string('B', 48)]
                }
            }
        };
        var required = ProjectKeyLibraryResolution.RequiredSlots(project, profiles);
        if (required.Count != 7 ||
            required[ProjectKeyLibraryResolution.TransportPicc] != "DF_KEY_AES" ||
            required[ProjectKeyLibraryResolution.ProductiveApplication("a1b2c3", 1)] != "DF_KEY_AES")
            throw new Exception("Profile did not produce all required exact key slots.");

        var entries = new List<KeyLibraryEntry>();
        var secrets = new List<KeyLibrarySecret>();
        var links = new List<ProjectKeyLibraryBinding>();
        var keyCounter = 0;
        foreach (var (slot, type) in required)
        {
            var keyId = Guid.NewGuid();
            var addr = new KeyLibraryAddress(keyId, 1);
            var hex = new string("0123456789ABCDEF"[keyCounter++], type == "DF_KEY_3K3DES" ? 48 : 32);
            entries.Add(new KeyLibraryEntry(customer, keyId, 1, slot, type, slot, "SIPORT", KeyLibraryContracts.Active));
            secrets.Add(new KeyLibrarySecret(addr, hex));
            links.Add(new ProjectKeyLibraryBinding(slot, addr));
        }

        var catalog = new KeyLibrarySnapshot(libraryId, 1, entries.ToArray());
        var vault = new KeyLibraryVaultPayload(catalog, secrets.ToArray());
        KeyLibraryVault.Validate(vault);
        var bound = ProjectKeyLibraryResolution.Bind(project, profiles, catalog, customer, links);
        if (bound.Project.KeyLibrary?.LibraryId != libraryId || bound.Project.KeyLibrary.CustomerId != customer ||
            !string.IsNullOrEmpty(bound.Transport.PiccKey.Value) ||
            !string.IsNullOrEmpty(bound.Productive.PiccKey.Value) ||
            bound.Transport.ApplicationKeys.Values.Any(x => !string.IsNullOrEmpty(x)) ||
            bound.Productive.ApplicationKeys.Values.SelectMany(x => x).Any(x => !string.IsNullOrEmpty(x)))
            throw new Exception("Project library binding must preserve only key-free references.");
        var unsynchronizedBound = JsonSerializer.Deserialize<ProjectDefinition>(
            JsonSerializer.Serialize(bound, ProjectJson.Options), ProjectJson.Options)!;
        unsynchronizedBound.Transport.ApplicationKeys.Clear(); // Simulate newly added profile types.
        var synchronizedBound = ProjectDraftFactory.Synchronize(unsynchronizedBound, profiles);
        if (synchronizedBound.Transport.ApplicationKeys.Values.Any(value => !string.IsNullOrEmpty(value)))
            throw new Exception("Synchronizing a catalog-bound project injected raw fallback transport keys.");
        var unresolved = ProjectContractValidator.Validate(synchronizedBound, profiles, requireProductiveSecrets: true);
        if (!unresolved.Any(issue => issue.Code == "KEY_LIBRARY_UNRESOLVED"))
            throw new Exception("A catalog-bound project was accepted as an already resolved build input.");
        if (ProjectContractValidator.Validate(synchronizedBound, profiles, requireProductiveSecrets: false)
            .Any(issue => issue.Code.StartsWith("TRANSPORT_", StringComparison.Ordinal)))
            throw new Exception("A key-free catalog-bound project was rejected as missing raw transport keys.");
        if (project.Project.KeyLibrary is not null || project.Transport.PiccKey.Value != new string('B', 32))
            throw new Exception("Binding unexpectedly changed the source project draft.");

        var encoded = JsonSerializer.Serialize(bound, ProjectJson.Options);
        if (encoded.Contains(new string('B', 32), StringComparison.Ordinal) ||
            !encoded.Contains(nameof(ProjectSection.KeyLibrary), StringComparison.Ordinal))
            throw new Exception("Serialized project contains a raw key or lost its library bindings.");
        var projectFile = Path.Combine(Path.GetTempPath(), "SieEncode-key-bind-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            ProjectJson.Save(projectFile, bound);
            var original = File.ReadAllBytes(projectFile);
            var revision = ConcurrentFileWriter.Capture(projectFile);
            Reject<InvalidDataException>(() => ProjectJson.Save(projectFile, CloneWithRawSecret()));
            Reject<InvalidDataException>(() => ProjectJson.Save(projectFile, CloneWithRawSecret(), revision));
            if (!File.ReadAllBytes(projectFile).SequenceEqual(original))
                throw new Exception("A rejected project write damaged the existing key-free document.");
            File.WriteAllText(projectFile, JsonSerializer.Serialize(CloneWithRawSecret(), ProjectJson.Options));
            Reject<InvalidDataException>(() => ProjectJson.Load(projectFile));
        }
        finally { if (File.Exists(projectFile)) File.Delete(projectFile); }

        var reloaded = JsonSerializer.Deserialize<ProjectDefinition>(encoded, ProjectJson.Options)!;
        if (reloaded.Project.KeyLibrary?.Bindings.Length != 7 ||
            reloaded.Project.KeyLibrary.Bindings[0].Key.Version != 1)
            throw new Exception("Exact library references did not survive project JSON.");

        var hydrated = ProjectKeyLibraryResolution.ResolveForBuild(reloaded, profiles, vault);
        if (!hydrated.TransientKeyLibraryResolution || hydrated.Project.KeyLibrary is not null)
            throw new Exception("Resolved plaintext project was not marked transient.");
        var scrubbedTransient = ProjectJson.WithoutAllSecrets(hydrated);
        if (!scrubbedTransient.TransientKeyLibraryResolution)
            throw new Exception("A sanitized transient project lost its do-not-persist marker.");
        Reject<InvalidDataException>(() => ProjectJson.Save(projectFile, scrubbedTransient));
        Reject<InvalidDataException>(() => ProjectJson.Save(projectFile, hydrated));
        Reject<InvalidDataException>(() => ProjectJson.Save(projectFile, hydrated, FileRevision.Missing));
        if (hydrated.Transport.PiccKey.Value != secrets[0].HexValue ||
            hydrated.Productive.PiccKey.Value != secrets[1].HexValue ||
            hydrated.Productive.ApplicationKeys["A1B2C3"][1] !=
            secrets.Single(s => s.Key == links.Single(l => l.Slot == "productive/application/A1B2C3/1").Key).HexValue)
            throw new Exception("The correct key version was not mapped to existing project fields.");

        var payload = ProjectKeyLibraryResolution.ResolveTransientPayload(reloaded, profiles, vault);
        if (!payload.TemporaryLibraryPayload)
            throw new Exception("The adapter lost its non-persistable library payload marker.");
        var forbiddenVaultFile = Path.Combine(Path.GetTempPath(), "SieEncode-forbidden-vault-" + Guid.NewGuid().ToString("N"));
        Reject<InvalidOperationException>(() => ProjectKeyVault.Save(forbiddenVaultFile, payload, "synthetic-strong-test-passphrase"));
        Reject<InvalidOperationException>(() => ProjectKeyVault.Save(forbiddenVaultFile, payload,
            "synthetic-strong-test-passphrase", FileRevision.Missing));
        Reject<InvalidOperationException>(() => ProjectKeyVault.SaveForRecipients(forbiddenVaultFile, payload,
            "synthetic-strong-test-passphrase", [], FileRevision.Missing));
        if (File.Exists(forbiddenVaultFile))
            throw new Exception("A transient catalog payload created a second persisted key store.");
        var rebuilt = ProjectKeyVault.Apply(reloaded, payload);
        if (!rebuilt.TransientKeyLibraryResolution || rebuilt.Project.KeyLibrary is not null)
            throw new Exception("The existing Vault adapter produced an unmarked plaintext catalog project.");
        Reject<InvalidDataException>(() => ProjectJson.Save(projectFile, rebuilt));
        if (rebuilt.Productive.PiccKey.Value != hydrated.Productive.PiccKey.Value ||
            rebuilt.Transport.ApplicationKeys["DF_KEY_3K3DES"] != hydrated.Transport.ApplicationKeys["DF_KEY_3K3DES"] ||
            rebuilt.Productive.ApplicationKeys["D4E5F6"][0] != hydrated.Productive.ApplicationKeys["D4E5F6"][0])
            throw new Exception("The existing ProjectKeyVault adapter lost a catalog key slot.");

        var truncated = links.Take(links.Count - 1).ToArray();
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, catalog, customer, truncated));
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, catalog, customer,
            links.Select((link, index) => index == 1 ? link with { Slot = links[0].Slot } : link).ToArray()));
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, catalog, customer,
            links.Select((link, index) => index == 1 ? link with { Key = new KeyLibraryAddress(Guid.NewGuid(), 1) } : link).ToArray()));
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, catalog, customer,
            links.Select((link, index) => index == 1 ? link with { Key = links.Last().Key } : link).ToArray()));

        var crossCustomer = catalog with { Keys = entries.Select((key, i) =>
            i == 1 ? key with { CustomerId = otherCustomer } : key).ToArray() };
        Reject<CryptographicException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, crossCustomer, customer, links));

        // Composite cards may use separate key domains for distinct customer AIDs.
        // The override must be explicit for the individual slot; the default
        // customer cannot be used to silently resolve that other customer's key.
        var customerBSlot = 3;
        var compositeCatalog = catalog with { Keys = entries.Select((key, i) =>
            i == customerBSlot ? key with { CustomerId = otherCustomer } : key).ToArray() };
        var compositeBindings = links.Select((link, i) =>
            i == customerBSlot ? link with { CustomerId = otherCustomer } : link).ToArray();
        var compositeProject = ProjectKeyLibraryResolution.Bind(
            project, profiles, compositeCatalog, customer, compositeBindings);
        var compositeVault = vault with { Catalog = compositeCatalog };
        var compositeResolved = ProjectKeyLibraryResolution.ResolveForBuild(compositeProject, profiles, compositeVault);
        if (compositeProject.Project.KeyLibrary?.Bindings[customerBSlot].CustomerId != otherCustomer ||
            compositeResolved.Transport.ApplicationKeys["DF_KEY_3K3DES"] != secrets[customerBSlot].HexValue)
            throw new Exception("Explicit per-application customer key ownership was lost.");
        Reject<CryptographicException>(() => ProjectKeyLibraryResolution.Bind(project, profiles,
            compositeCatalog, customer, links));
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, catalog,
            customer, links.Select((link, i) => i == customerBSlot ? link with { CustomerId = Guid.Empty } : link)));

        VerifyAuthorizedSession(compositeProject, profiles, compositeVault with
        {
            Catalog = compositeCatalog with { Customers = [new(customer, "Synthetic A"), new(otherCustomer, "Synthetic B")] }
        }, customer, otherCustomer);

        var retired = catalog with { Keys = entries.Select((key, i) =>
            i == 1 ? key with { Status = KeyLibraryContracts.Retired } : key).ToArray() };
        Reject<InvalidOperationException>(() => ProjectKeyLibraryResolution.Bind(project, profiles, retired, customer, links));
        Reject<CryptographicException>(() => ProjectKeyLibraryResolution.ResolveForBuild(
            reloaded, profiles, vault with { Catalog = catalog with { LibraryId = Guid.NewGuid() } }));
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.ResolveForBuild(
            reloaded, profiles, vault with { Catalog = catalog with { Keys = entries.Skip(1).ToArray() },
                Secrets = secrets.Skip(1).ToArray() }));
        Reject<InvalidDataException>(() => ProjectKeyLibraryResolution.ResolveForBuild(
            CloneWithRawSecret(), profiles, vault));
        Reject<InvalidOperationException>(() => ProjectKeyLibraryResolution.ResolveForBuild(project, profiles, vault));

        var both = ProjectJson.WithoutAllSecrets(project);
        both.Project.GroupVault = new ProjectGroupVaultBinding(libraryId, "keys");
        Reject<InvalidOperationException>(() => ProjectKeyLibraryResolution.Bind(both, profiles, catalog, customer, links));

        ProjectDefinition CloneWithRawSecret()
        {
            var copy = JsonSerializer.Deserialize<ProjectDefinition>(encoded, ProjectJson.Options)!;
            copy.Productive.PiccKey.Value = new string('B', 32);
            return copy;
        }
    }

    private static void VerifyAuthorizedSession(ProjectDefinition project, ProfileLibrary profiles,
        KeyLibraryVaultPayload vault, Guid customerA, Guid customerB)
    {
        var directory = Path.Combine(Path.GetTempPath(), "SieEncode-library-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var now = DateTimeOffset.UtcNow;
        var libraryId = vault.Catalog.LibraryId;
        using var authority = RSA.Create(3072);
        using var fullKey = RSA.Create(3072);
        using var aKey = RSA.Create(3072);
        using var bKey = RSA.Create(3072);
        using var recoveryKey = RSA.Create(3072);
        X509Certificate2 Make(string name, RSA key) => new CertificateRequest("CN=" + name, key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        using var full = Make("Synthetic all", fullKey);
        using var a = Make("Synthetic A", aKey);
        using var b = Make("Synthetic B", bKey);
        using var recovery = Make("Synthetic recovery", recoveryKey);
        OfflineVaultDevice Device(X509Certificate2 c) => new(c.Subject, CertificateVaultService.Fingerprint(c),
            Convert.ToBase64String(c.RawData), true);
        var policy = new OfflineGroupPolicy(OfflineGroupPolicyService.Format, 2, libraryId, 1,
            [new("keys", "Keys", ["full", "a", "b"])])
        {
            CustomerScopesEnabled = true,
            People = [new OfflineVaultPerson("full", "Full", true, [Device(full)]) { AllKeyLibraryCustomers = true },
                new OfflineVaultPerson("a", "A", true, [Device(a)]) { KeyLibraryCustomers = [customerA] },
                new OfflineVaultPerson("b", "B", true, [Device(b)]) { KeyLibraryCustomers = [customerB] }],
            RecoveryDevices = [Device(recovery)]
        };
        var publicKey = authority.ExportSubjectPublicKeyInfo();
        GroupEnrollmentPackage Enrollment(OfflineGroupPolicy p) => new(GroupEnrollmentPackages.Format, 1,
            libraryId, publicKey, OfflineGroupPolicyService.Sign(p, authority));
        try
        {
            var enrolled = Enrollment(policy);
            var trust = new OfflineGroupTrustStore(Path.Combine(directory, "trust.bin"), libraryId,
                new OfflineGroupTrustTests.TestProtection());
            trust.Enroll(publicKey, OfflineGroupTrustStore.AdministratorFingerprint(publicKey), enrolled.Policy);
            var path = Path.Combine(directory, "library.json");
            var signed = ScopedKeyLibraryVault.Protect(vault, enrolled, authority, "keys", now);
            File.WriteAllBytes(path, KeyLibrarySyncWire.Write(signed));
            var current = trust.LoadOffline();
            X509Certificate2 Select(X509Certificate2[] identities, string? pending = null) =>
                ProjectKeyLibrarySession.SelectForSync(project.Project.KeyLibrary!, current, "keys", identities, pending, now);
            var active = Select([recovery, a, b, full]);
            if (active != full || Select([b, a, full], CertificateVaultService.Fingerprint(a)) != a)
                throw new Exception("Sync did not retain the correct identity for the project or pending transfer.");
            Reject<CryptographicException>(() => Select([full], CertificateVaultService.Fingerprint(a)));
            Reject<CryptographicException>(() => Select([recovery]));
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.SelectForSync(
                project.Project.KeyLibrary!, current, "keys", [full], null, now.AddDays(2)));
            // A partial identity can receive policy changes, not borrow another
            // identity's customer permissions to open this project.
            var partial = Select([a, b]);
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.Resolve(
                project, profiles, path, trust, "keys", partial, now));
            var result = ProjectKeyLibrarySession.Resolve(project, profiles, path, trust, "keys", active, now);
            if (!result.Hydrated.TransientKeyLibraryResolution || result.Basis.Customers.Length != 2 ||
                result.Basis.DeviceFingerprint != CertificateVaultService.Fingerprint(full) ||
                result.Basis.CatalogRevision != vault.Catalog.Revision)
                throw new Exception("Multi-customer session did not retain exact key-free authorization basis.");
            ProjectKeyLibrarySession.RequireCurrent(result.Basis, path, trust, full, now);
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.Resolve(project, profiles, path, trust, "keys", a, now));
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.Resolve(project, profiles, path, trust, "keys", b, now));
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.Resolve(project, profiles, path, trust, "keys", recovery, now));
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.RequireCurrent(result.Basis, path, trust, a, now));
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.RequireCurrent(result.Basis, path, trust, full, now.AddDays(2)));
            var original = File.ReadAllBytes(path);
            File.AppendAllText(path, " ");
            Reject<InvalidOperationException>(() => ProjectKeyLibrarySession.RequireCurrent(result.Basis, path, trust, full, now));
            File.WriteAllBytes(path, original);
            var next = Enrollment(policy with { Revision = 2 });
            trust.AcceptPackageUpdate(next, result.Basis.Policy);
            Reject<InvalidOperationException>(() => ProjectKeyLibrarySession.RequireCurrent(result.Basis, path, trust, full, now));
            Reject<CryptographicException>(() => ProjectKeyLibrarySession.Resolve(project, profiles, path, trust, "keys", full, now));

            // Catalog recognition must not treat the independent legacy project
            // Vault or shared rfPrj output as a fallback for a bound project.
            var projectPath = Path.Combine(directory, "project.json");
            ProjectJson.Save(projectPath, project);
            var entry = new ProjectCatalog().Scan(directory).Single(e => e.SourcePath == projectPath);
            if (!entry.HasLibraryBinding || !entry.SecureOnDemand || !entry.CanOpenStation ||
                entry.HasVault || entry.HasOperationalBuild)
                throw new Exception("Catalog-bound project was not marked as on-demand only.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Invalid project-library binding was accepted: " + typeof(T).Name);
    }
}
