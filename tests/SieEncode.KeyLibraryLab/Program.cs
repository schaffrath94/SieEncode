using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.App;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

// Development-only console probe. One operation per process, no settings,
// certificate store, installed Studio, card, clipboard or network access.
internal sealed class LibraryLab
{
    private const string Group = "keys";
    private readonly Guid id;
    private readonly string local, own, other;
    private readonly bool twoUsers;
    private readonly OfflineGroupTrustStore trust;
    private readonly CentralKeyLibraryCursorStore cursor;
    private readonly KeyLibraryPolicyTransitionJournal journal;
    private readonly OfflineGroupAdministrationStore administration;
    private readonly CentralKeyLibraryStore center;
    private string Vault => Path.Combine(local, "catalog.json");
    private string Project => Path.Combine(local, "project.json");
    private string PersonalProject => Path.Combine(local, "personal.project.json");
    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    private LibraryLab(Guid run, bool member, bool separate)
    {
        id = run;
        twoUsers = separate;
        var prefix = "SieEncode-LibraryLab-" + id.ToString("N") + "-";
        var root = separate ? Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments) : Path.GetTempPath();
        if (!Path.IsPathFullyQualified(root)) throw new InvalidOperationException();
        own = Path.Combine(root, prefix + (member ? "member" : "lead"));
        other = Path.Combine(root, prefix + (member ? "lead" : "member"));
        local = Path.Combine(Path.GetTempPath(), prefix + (member ? "member-private" : "lead-private"));
        trust = new(Path.Combine(local, "trust.bin"), id, new WindowsGroupTrustProtection(id));
        cursor = new(Path.Combine(local, "cursor.bin"), id, new WindowsGroupTrustProtection(id, syncState: true));
        journal = new(Path.Combine(local, "transition.bin"), id, Vault, new WindowsGroupTrustProtection(id, policyTransition: true));
        administration = new(Path.Combine(local, "authority.bin"), id, new WindowsGroupTrustProtection(id, signingAuthority: true));
        center = new(Path.Combine(local, "center.json"), id);
    }

    private static int Main(string[] args)
    {
        if (args.Length != 4 || args[0] is not ("Local" or "VirtualBox") ||
            !Guid.TryParseExact(args[1], "N", out var run) || run == Guid.Empty) return 2;
        try
        {
            var lab = new LibraryLab(run, args[2].StartsWith("member-", StringComparison.Ordinal), args[0] == "VirtualBox");
            var result = lab.Run(args[2], args[3]);
            Console.WriteLine("PASS " + args[2] + " " + result);
            return 0;
        }
        catch (Exception ex)
        {
            // Do not log serialized documents, values, names or paths.
            Console.Error.WriteLine("FAIL " + ex.GetType().Name + " " + ex.TargetSite?.Name);
            return 1;
        }
    }

    private string Run(string phase, string pin)
    {
        switch (phase)
        {
            case "member-invite": return Invite();
            case "lead-create": return Create(pin);
            case "member-register": Register(pin); break;
            case "lead-serve": Serve(1); break;
            case "member-install": Install(); break;
            case "lead-change": Change(2); break;
            case "member-offline": Offline(); break;
            case "lead-serve-change": Serve(2); break;
            case "member-interrupt": Interrupt(); break;
            case "member-resume": Resume(); break;
            case "lead-revoke": Revoke(); break;
            case "member-old-copy": OldCopy(); break;
            case "lead-refuse": Refuse(); break;
            case "lead-clean": case "member-clean": Clean(local); Clean(own); break;
            default: throw new ArgumentException();
        }
        return "OK";
    }

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (success) return;
        Console.Error.WriteLine("CHECK " + line);
        throw new InvalidOperationException();
    }

    private static void Denied(Action operation, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        try { operation(); }
        catch (CryptographicException) { return; }
        Check(false, line);
    }

    private void Start()
    {
        foreach (var directory in new[] { local, own })
        {
            Check(!Path.Exists(directory));
            Directory.CreateDirectory(directory);
            Write(directory, "lab.id", id.ToByteArray());
        }
    }

    private void Clean(string directory)
    {
        if (!Directory.Exists(directory)) return;
        Check((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0 &&
            Read(directory, "lab.id").SequenceEqual(id.ToByteArray()));
        // Only this randomly named lab folder, without subdirectories or links.
        var files = new DirectoryInfo(directory).GetFileSystemInfos();
        Check(files.All(f => (f.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0));
        foreach (var file in files.OrderBy(f => f.Name == "lab.id")) file.Delete();
        Directory.Delete(directory);
    }

    private static void Write(string root, string name, byte[] bytes)
    {
        using var file = new FileStream(Path.Combine(root, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        file.Write(bytes);
    }

    private static byte[] Read(string root, string name)
    {
        using var file = File.OpenRead(Path.Combine(root, name));
        Check(file.Length is > 0 and <= KeyLibrarySyncWire.MaximumEncryptedBytes);
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private void Send<T>(string file, T obj) where T : class => Write(own, file, KeyLibrarySyncWire.Write(obj));
    private T Receive<T>(string file) where T : class => KeyLibrarySyncWire.Read<T>(
        Read(other, file), KeyLibrarySyncWire.MaximumEncryptedBytes);

    private X509Certificate2 NewIdentity(string name)
    {
        using var key = RSA.Create(3072);
        using var identity = new CertificateRequest("CN=Synthetic " + name, key, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1).CreateSelfSigned(Now.AddMinutes(-5), Now.AddDays(1));
        var bytes = identity.Export(X509ContentType.Pfx);
        try { Write(local, name + ".bin", new WindowsGroupTrustProtection(id).Protect(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        return Identity(name);
    }

    private X509Certificate2 Identity(string name)
    {
        var bytes = new WindowsGroupTrustProtection(id).Unprotect(Read(local, name + ".bin"));
        try { return new X509Certificate2(bytes, (string?)null, X509KeyStorageFlags.EphemeralKeySet); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static OfflineVaultDevice Device(X509Certificate2 c) =>
        new(c.Subject, CertificateVaultService.Fingerprint(c), Convert.ToBase64String(c.RawData), true);

    private string Invite()
    {
        Start();
        using var member = NewIdentity("member");
        Write(own, "member.cer", member.RawData);
        // Only a known, non-secret marker crosses profiles for the DPAPI test.
        var protection = new WindowsGroupTrustProtection(id);
        Write(own, "marker.bin", protection.Protect(id.ToByteArray()));
        Check(protection.Unprotect(Read(own, "marker.bin")).SequenceEqual(id.ToByteArray()));
        return CertificateVaultService.Fingerprint(member);
    }

    private X509Certificate2 MemberPublic()
    {
        var bytes = Read(other, "member.cer");
        Check(X509Certificate2.GetCertContentType(bytes) == X509ContentType.Cert);
        return new X509Certificate2(bytes);
    }

    private string Create(string memberPin)
    {
        Start();
        var marker = Read(other, "marker.bin");
        byte[] OpenMarker() => new WindowsGroupTrustProtection(id).Unprotect(marker);
        if (twoUsers) Denied(() => OpenMarker());
        else Check(OpenMarker().SequenceEqual(id.ToByteArray()));

        using var lead = NewIdentity("lead");
        using var recovery = NewIdentity("recovery");
        using var member = MemberPublic();
        Check(!member.HasPrivateKey && CertificateVaultService.Fingerprint(member) == memberPin);
        var initial = administration.Create();
        var people = administration.UpdateDirectory(
            [new("lead", "Lead", true, [Device(lead)]), new("member", "Member", true, [Device(member)])],
            [new OfflineVaultGroup(Group, "Lab", ["lead"])], GroupEnrollmentPackages.Validate(initial).Checkpoint);
        var package = administration.UpdateRecoveryDevices([Device(recovery)], GroupEnrollmentPackages.Validate(people).Checkpoint);
        var pin = OfflineGroupTrustStore.AdministratorFingerprint(package.AdministratorPublicKey);
        trust.Enroll(package.AdministratorPublicKey, pin, package.Policy);
        var north = new KeyLibraryEntry(Guid.NewGuid(), Guid.NewGuid(), 1, "North", "DF_KEY_AES", "PICC", "Lab", KeyLibraryContracts.Active);
        var south = north with { CustomerId = Guid.NewGuid(), KeyId = Guid.NewGuid(), Name = "South" };
        KeyLibrarySecret RandomSecret(KeyLibraryEntry e) => new(new(e.KeyId, e.Version), Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
        var payload = new KeyLibraryVaultPayload(new(id, 1, [north, south])
            { Customers = [new(north.CustomerId, "North"), new(south.CustomerId, "South")] }, [RandomSecret(north), RandomSecret(south)]);
        var signed = administration.SignKeyLibraryMutation(trust, "create", Group, FileRevision.Missing, payload);
        var file = KeyLibraryVaultStore.Create(Vault, payload, trust, Group, [lead], Now, signed, administration);
        var empty = center.Register(package, pin);
        var transfer = KeyLibrarySyncClient.PrepareUpload(Vault, trust, administration, Group, empty, [lead]);
        cursor.RememberReconciled(center.Accept(transfer, lead, Now), file);
        Check(!center.IsAuthorizedTlsMember(member, Now));
        Change(1);
        Write(own, "enrollment.json", GroupEnrollmentPackages.Write(administration.ExportPublic()));
        return pin;
    }

    private sealed class Transport(Func<CentralKeyLibraryHead> read, Func<SignedKeyLibraryPolicyTransition, CentralKeyLibraryHead>? submit = null)
        : IKeyLibraryPolicyTransitionTransport
    {
        public Task<CentralKeyLibraryHead> ReadHeadAsync(CancellationToken cancellationToken = default) => Task.FromResult(read());
        public Task<CentralKeyLibraryHead> ChangePolicyAsync(SignedKeyLibraryPolicyTransition transition,
            CancellationToken cancellationToken = default) => Task.FromResult((submit ?? throw new InvalidOperationException())(transition));
    }

    private void Change(int step)
    {
        using var lead = Identity("lead");
        var before = center.ReadHead();
        var live = center.ReadAuthorizedSnapshot(KeyLibraryDownloadAuthorization.Sign(before, lead, Now), lead, Now);
        var policy = trust.LoadOffline().Policy;
        var full = KeyLibraryVaultStore.Load(Vault, trust, Group, [lead], requireFull: true);
        var customer = full.Catalog.Customers.Single(c => c.Name == (step == 1 ? "North" : "South"));
        var proposed = policy with
        {
            CustomerScopesEnabled = true, Revision = policy.Revision + 1,
            People = policy.People.Select(p => p.Id == "lead" ? p with { AllKeyLibraryCustomers = true } :
                p with { Enabled = step != 3, KeyLibraryCustomers = [customer.CustomerId], AllowKeyLibraryView = step == 1 }).ToArray(),
            Groups = [new(Group, "Lab", ["lead", "member"])]
        };
        var transition = administration.PrepareKeyLibraryPolicyTransition(trust, before, live.Transfer, lead, Now, true, proposed);
        journal.Stage(trust, cursor, before, transition, lead, true);
        var transport = new Transport(center.ReadHead, t => center.AcceptPolicyTransition(t, lead, Now));
        var head = journal.ResumeAsync(transport, trust, cursor, lead, administration: administration).GetAwaiter().GetResult();
        Check(!journal.HasPending && head == center.ReadHead() && head.CatalogRevision == before.CatalogRevision &&
            head.CentralRevision > before.CentralRevision && head.CiphertextSha256 != before.CiphertextSha256);
        Send("head" + step, head);
    }

    private CentralKeyLibraryHead Head(int step) => Receive<CentralKeyLibraryHead>("head" + step);

    private void Register(string pin)
    {
        var enrollment = GroupEnrollmentPackages.Read(Read(other, "enrollment.json"));
        var policy = trust.Enroll(enrollment.AdministratorPublicKey, pin, enrollment.Policy);
        Check(policy.Checkpoint == Head(1).Policy && policy.Policy.CustomerScopesEnabled);
        using var member = Identity("member");
        Send("request1", KeyLibraryDownloadAuthorization.Sign(Head(1), member, Now));
    }

    private void Serve(int step)
    {
        using var member = MemberPublic();
        using var lead = Identity("lead");
        var request = Receive<SignedKeyLibraryDownload>("request" + step);
        Denied(() => center.ReadAuthorizedSnapshot(request, lead, Now));
        var snapshot = center.ReadAuthorizedSnapshot(request, member, Now);
        Denied(() => center.ReadAuthorizedSnapshot(request, member, Now));
        Send("signed" + step, snapshot);
    }

    private static ProfileLibrary Profiles() => ProfileLibrary.FromProfiles(
    [
        new ProfileDefinition
        {
            Profile = new ProfileMetadata { Id = "lab", Code = "LAB", Kind = "base", Name = "Synthetic", Version = "1" },
            Applications =
            [
                new ApplicationDefinition
                {
                    Id = "A1B2C3", Name = "Lab", KeyCount = 1, KeyType = "DF_KEY_AES",
                    TransportKeySettings = "0F", ProductiveKeySettings = "05", ChangeKeyMode = "ChangeKeyUsingMK",
                    Files = [new()
                    {
                        Id = 3, Name = "Test", Type = "BackupFile", Size = 79, Communication = "CM_MAC",
                        Access = new() { Read = 0, Write = 0, ReadWrite = 0, Change = 0 },
                        CreationSettings = new() { Communication = "CM_PLAIN", Access = new() }
                    }]
                }
            ]
        }
    ]);

    private void Install()
    {
        using var member = Identity("member");
        var snapshot = Receive<CentralKeyLibrarySnapshot>("signed1");
        Check(snapshot.Head == Head(1));
        var file = KeyLibrarySyncClient.InstallDownloadedSnapshot(Vault, trust, Group, snapshot.Head,
            snapshot.Transfer, [member], FileRevision.Missing);
        cursor.RememberReconciled(snapshot.Head, file);
        var library = KeyLibraryVaultStore.Load(Vault, trust, Group, [member]);
        var key = library.Catalog.Keys.Single();
        var value = library.Secrets.Single();
        Check(library.Catalog.Customers.Single().Name == "North" && key.Name == "North");
        Denied(() => KeyLibraryVaultStore.Load(Vault, trust, Group, [member], requireFull: true));
        string Get(bool copy) => KeyLibraryDisclosure.ReadSelected(Vault, trust, Group, member,
            snapshot.Head.Policy, library.Catalog.Revision, file, key, copy, Now);
        Check(Get(false) == value.HexValue);
        Denied(() => Get(true));
        var actor = KeyLibraryDisclosure.RequireMember(trust.LoadOffline(), Group, member, Now);
        KeyLibraryDisclosureAudit.RecordSigned(local, new WindowsGroupTrustProtection(id, disclosureAudit: true),
            new(Guid.NewGuid(), Now, id, Group, actor.PersonId, actor.DeviceFingerprint, key.CustomerId,
                key.KeyId, key.Version, library.Catalog.Revision, snapshot.Head.Policy, "view-requested"), member);

        var profiles = Profiles();
        var draft = ProjectDraftFactory.Create(profiles, "Synthetic");
        draft.Transport.PiccKey = new KeyReference { Type = "DF_KEY_AES", Value = "" };
        var slots = ProjectKeyLibraryResolution.RequiredSlots(draft, profiles);
        var bound = ProjectKeyLibraryResolution.Bind(draft, profiles, library.Catalog, key.CustomerId,
            slots.Keys.Select(slot => new ProjectKeyLibraryBinding(slot, value.Key)));
        ProjectKeyLibraryResolution.EnsureSafeStoredProject(bound);
        ProjectJson.Save(Project, bound, FileRevision.Missing);
        Check(!File.ReadAllText(Project).Contains(value.HexValue, StringComparison.OrdinalIgnoreCase));

        // This local project has its own recipient, independent of the team identity.
        using var personal = NewIdentity("personal");
        var draftPersonal = ProjectDraftFactory.Create(profiles, "Personal");
        draftPersonal.Productive.PiccKey.Value = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        draftPersonal.Productive.ApplicationKeys["A1B2C3"] = [Convert.ToHexString(RandomNumberGenerator.GetBytes(16))];
        ProjectJson.Save(PersonalProject, ProjectJson.WithoutAllSecrets(draftPersonal), FileRevision.Missing);
        var text = File.ReadAllText(PersonalProject);
        Check(!text.Contains(draftPersonal.Productive.PiccKey.Value, StringComparison.OrdinalIgnoreCase) &&
            !text.Contains(draftPersonal.Productive.ApplicationKeys["A1B2C3"].Single(), StringComparison.OrdinalIgnoreCase));
        ProjectKeyVault.SaveForRecipients(ProjectKeyVault.GetPath(PersonalProject), ProjectKeyVault.FromProject(draftPersonal),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)), [(personal, "Synthetic")], FileRevision.Missing);
    }

    private void CheckPreviews()
    {
        // Even a read from either vault would fail. A preview must not grant build access.
        using var teamLock = File.Open(Vault, FileMode.Open, FileAccess.Read, FileShare.None);
        using var personalLock = File.Open(ProjectKeyVault.GetPath(PersonalProject), FileMode.Open, FileAccess.Read, FileShare.None);
        foreach (var path in new[] { Project, PersonalProject })
        {
            var saved = ProjectJson.Load(path);
            Check((saved.Project.KeyLibrary is not null) == (path == Project));
            var profiles = Profiles();
            var plan = OfficialBridgeCheckPlan.CreateForBoundProject(profiles, saved);
            var expected = path == Project ? "KEY_LIBRARY_UNRESOLVED" : "PRODUCTIVE_PICC";
            Check(ProjectContractValidator.Validate(saved, profiles, requireProductiveSecrets: true)
                .Any(issue => issue.Code == expected));
            Check(plan.RequiresUid && plan.TaskCount == 4 && plan.Checks.All(check => check.ApplicationId == "A1B2C3") &&
                plan.Checks.Single(check => check.FileNumber is not null).FileNumber == 3 &&
                RfPrjSecretProtection.FindPlaintextSecretElements(plan.Project).Count == 0);
        }
    }

    private void Offline()
    {
        CheckPreviews();
        using var member = Identity("member");
        using var personal = Identity("personal");
        var personalVault = ProjectKeyVault.GetPath(PersonalProject);
        Denied(() => ProjectKeyVault.LoadWithCertificates(personalVault, [member]));
        var personalKeys = ProjectKeyVault.LoadWithCertificates(personalVault, [personal]);
        var standalone = ProjectKeyVault.Apply(ProjectJson.Load(PersonalProject), personalKeys);
        Check(ProjectContractValidator.Validate(standalone, Profiles(), requireProductiveSecrets: true).Count == 0);

        var library = KeyLibraryVaultStore.Load(Vault, trust, Group, [member]);
        var source = ProjectJson.Load(Project);
        Denied(() => ProjectKeyLibrarySession.Resolve(source, Profiles(), Vault, trust, Group, personal, Now));
        var (project, basis) = ProjectKeyLibrarySession.Resolve(source, Profiles(), Vault, trust, Group, member, Now);
        ProjectKeyLibrarySession.RequireCurrent(basis, Vault, trust, member, Now);
        Check(ProjectContractValidator.Validate(project, Profiles(), requireProductiveSecrets: true).Count == 0);
        Check(project.Productive.PiccKey.Value == library.Secrets.Single().HexValue &&
            project.Productive.ApplicationKeys["A1B2C3"].Single() == library.Secrets.Single().HexValue);
        var audit = KeyLibraryDisclosureAudit.ReadLocal(local, new WindowsGroupTrustProtection(id, disclosureAudit: true), trust.LoadOffline());
        Check(audit.InvalidCount == 0 && audit.Records.Single().SignatureVerified && audit.Records.Single().Entry.Operation == "view-requested");
        Send("request2", KeyLibraryDownloadAuthorization.Sign(Head(2), member, Now));
    }

    private void Interrupt()
    {
        using var member = Identity("member");
        var snapshot = Receive<CentralKeyLibrarySnapshot>("signed2");
        Check(snapshot.Head == Head(2));
        journal.StageReceived(trust, cursor, Head(1), snapshot, member);
        // End the process after the trusted policy advances, before replacing the vault.
        trust.AcceptPackageUpdate(snapshot.Enrollment, Head(1).Policy);
        Check(journal.HasPending && journal.IsReceiveOnly && ConcurrentFileWriter.Capture(Vault).Sha256 == Head(1).CiphertextSha256);
        Denied(() => KeyLibraryVaultStore.Load(Vault, trust, Group, [member]));
    }

    private void Resume()
    {
        using var member = Identity("member");
        Check(journal.HasPending && journal.IsReceiveOnly);
        var head = journal.ResumeAsync(new Transport(() => Head(2)), trust, cursor, member).GetAwaiter().GetResult();
        Check(head == Head(2) && !journal.HasPending && cursor.ReadReconciledHead() == head);
        Denied(() => cursor.RequireNotRolledBack(Head(1)));
        var library = KeyLibraryVaultStore.Load(Vault, trust, Group, [member]);
        Check(library.Catalog.Customers.Single().Name == "South" && library.Secrets.Length == 1);
        Denied(() => KeyLibraryDisclosure.ReadSelected(Vault, trust, Group, member, head.Policy, head.CatalogRevision,
            ConcurrentFileWriter.Capture(Vault), library.Catalog.Keys.Single(), false, Now));
        // The metadata preview still works after losing North. It must not authorize its keys.
        CheckPreviews();
        Denied(() => ProjectKeyLibrarySession.Resolve(ProjectJson.Load(Project), Profiles(), Vault, trust, Group, member, Now));
        try { ProjectKeyLibraryResolution.ResolveForBuild(ProjectJson.Load(Project), Profiles(), library); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Obsolete binding accepted");
    }

    private void Revoke()
    {
        Change(3);
        using var recovery = Identity("recovery");
        using var lead = Identity("lead");
        using var member = MemberPublic();
        Check(!center.IsAuthorizedTlsMember(member, Now) && !center.IsAuthorizedTlsMember(recovery, Now));
        var recovered = KeyLibraryVaultStore.Load(Vault, trust, Group, [recovery], recovery: true);
        var complete = KeyLibraryVaultStore.Load(Vault, trust, Group, [lead], requireFull: true);
        Check(recovered.Secrets.Length == 2 && recovered.Secrets.All(s => complete.Secrets.Contains(s)));
        Denied(() => KeyLibraryVaultStore.Load(Vault, trust, Group, [recovery]));
        var passphrase = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var backup = administration.ExportPrivateBackup(passphrase);
        var restored = new OfflineGroupAdministrationStore(Path.Combine(local, "restored.bin"), id,
            new WindowsGroupTrustProtection(id, signingAuthority: true));
        restored.RestorePrivateBackup(backup, passphrase, trust);
        Check(restored.RequireLocalAuthority(trust) == trust.LoadOffline().Checkpoint);
    }

    private void OldCopy()
    {
        using var member = Identity("member");
        // Revocation denies the next central issue. It cannot retract yesterday's offline copy.
        Check(Head(3).CentralRevision > Head(2).CentralRevision &&
            KeyLibraryVaultStore.Load(Vault, trust, Group, [member]).Catalog.Customers.Single().Name == "South");
        Send("request3", KeyLibraryDownloadAuthorization.Sign(Head(3), member, Now));
    }

    private void Refuse()
    {
        using var member = MemberPublic();
        var request = Receive<SignedKeyLibraryDownload>("request3");
        var before = center.ReadHead();
        Denied(() => center.ReadAuthorizedSnapshot(request, member, Now));
        Check(center.ReadHead() == before);
    }
}
