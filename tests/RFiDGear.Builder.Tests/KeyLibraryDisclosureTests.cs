using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;

internal static class KeyLibraryDisclosureTests
{
    public static void Verify()
    {
        var directory = Path.Combine(Path.GetTempPath(), "SieEncode-disclosure-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var id = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var keyId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        using var authority = RSA.Create(3072);
        using var viewKey = RSA.Create(3072);
        using var copyKey = RSA.Create(3072);
        using var ordinaryKey = RSA.Create(3072);
        using var recoveryKey = RSA.Create(3072);
        X509Certificate2 Certificate(string name, RSA key) => new CertificateRequest("CN=" + name, key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        using var view = Certificate("Synthetic viewer", viewKey);
        using var copy = Certificate("Synthetic copier", copyKey);
        using var ordinary = Certificate("Synthetic member", ordinaryKey);
        using var recovery = Certificate("Synthetic recovery", recoveryKey);
        OfflineVaultDevice Device(X509Certificate2 c) => new(c.Subject,
            CertificateVaultService.Fingerprint(c), Convert.ToBase64String(c.RawData), true);
        var viewer = new OfflineVaultPerson("viewer", "Viewer", true, [Device(view)]) { AllowKeyLibraryView = true };
        var copier = new OfflineVaultPerson("copier", "Copier", true, [Device(copy)])
            { AllowKeyLibraryView = true, AllowKeyLibraryCopy = true };
        var plain = new OfflineVaultPerson("member", "Member", true, [Device(ordinary)]);
        var policy = new OfflineGroupPolicy(OfflineGroupPolicyService.Format, 2, id, 1,
            [new("keys", "Keys", ["viewer", "copier", "member"])])
            { People = [viewer, copier, plain], RecoveryDevices = [Device(recovery)] };
        try
        {
            Reject<InvalidDataException>(() => OfflineGroupPolicyService.Sign(
                policy with { People = [viewer with { AllowKeyLibraryView = false, AllowKeyLibraryCopy = true }, copier, plain] },
                authority));
            var signed = OfflineGroupPolicyService.Sign(policy, authority);
            var trust = new OfflineGroupTrustStore(Path.Combine(directory, "trust.bin"), id,
                new OfflineGroupTrustTests.TestProtection());
            var publicKey = authority.ExportSubjectPublicKeyInfo();
            trust.Enroll(publicKey, OfflineGroupTrustStore.AdministratorFingerprint(publicKey), signed);
            var verified = trust.LoadOffline();
            var readAccess = KeyLibraryDisclosure.RequireMember(verified, "keys", view, now);
            var copyAccess = KeyLibraryDisclosure.RequireMember(verified, "keys", copy, now);
            var memberAccess = KeyLibraryDisclosure.RequireMember(verified, "keys", ordinary, now);
            if (!readAccess.CanView || readAccess.CanCopy || !copyAccess.CanView || !copyAccess.CanCopy ||
                memberAccess.CanView || memberAccess.CanCopy || copyAccess.PersonId != copier.Id)
                throw new Exception("Signed disclosure permissions did not remain separate.");
            Reject<CryptographicException>(() => KeyLibraryDisclosure.RequireMember(verified, "keys", recovery, now));
            Reject<CryptographicException>(() => KeyLibraryDisclosure.RequireMember(verified, "keys", view, now.AddDays(2)));
            Reject<CryptographicException>(() => KeyLibraryDisclosure.RequireMember(verified, "missing", copy, now));
            var entry = new KeyLibraryEntry(customer, keyId, 1, "Synthetic key", "DF_KEY_AES", "PICC", "SIPORT", KeyLibraryContracts.Active);
            // Only synthetic test data; not a real card or customer key.
            var secret = new string('E', 32);
            var payload = new KeyLibraryVaultPayload(new(id, 1, [entry])
                { Customers = [new(customer, "Synthetic customer")] }, [new(new(keyId, 1), secret)]);
            var path = Path.Combine(directory, "vault.json");
            var authorization = KeyLibraryMutationAuthorization.Sign(
                KeyLibraryMutationAuthorization.Prepare("create", id, "keys", verified.Checkpoint,
                    FileRevision.Missing, payload), authority);
            var file = KeyLibraryVaultStore.Create(path, payload, trust, "keys", [view], now, authorization);
            string Read(X509Certificate2 cert, bool copying, KeyLibraryEntry? selected = null,
                long revision = 1, FileRevision? expected = null) =>
                KeyLibraryDisclosure.ReadSelected(path, trust, "keys", cert, verified.Checkpoint,
                    revision, expected ?? file, selected ?? entry, copying, now);
            if (Read(view, false) != secret || Read(copy, true) != secret)
                throw new Exception("Authorized exact-version human disclosure failed.");
            Reject<CryptographicException>(() => Read(view, true));
            Reject<CryptographicException>(() => Read(ordinary, false));
            // The management dialog holds a real signing authority in addition to
            // the personal device. It must still obey both personal flags.
            var administration = new OfflineGroupAdministrationStore(Path.Combine(directory, "admin.bin"),
                id, new OfflineGroupTrustTests.TestProtection());
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            administration.RestorePrivateBackup(GroupPrivateKeyBackups.Protect(authority,
                new GroupPrivateKeyContext(id, GroupPrivateKeyBackups.Administrator), password), password, trust);
            string Manage(X509Certificate2 device, bool copying) =>
                KeyLibraryDisclosure.ReadSelected(path, trust, "keys", device, verified.Checkpoint,
                    1, file, entry, copying, now, administration);
            if (Manage(view, false) != secret || Manage(copy, true) != secret)
                throw new Exception("Management lost authorized personal disclosure.");
            Reject<CryptographicException>(() => Manage(ordinary, false));
            Reject<CryptographicException>(() => Manage(view, true));
            Reject<CryptographicException>(() => Manage(recovery, false));
            Reject<ConcurrentFileChangeException>(() => Read(copy, false, entry with { CustomerId = Guid.NewGuid() }));
            Reject<ConcurrentFileChangeException>(() => Read(copy, false, entry with { Status = KeyLibraryContracts.Retired }));
            Reject<ConcurrentFileChangeException>(() => Read(copy, false, revision: 2));
            Reject<ConcurrentFileChangeException>(() => Read(copy, false, expected: FileRevision.Missing));
            // Metadata-only local record, protected; no key material argument.
            var auditDirectory = Path.Combine(directory, "audit");
            var protector = new OfflineGroupTrustTests.TestProtection();
            var audit = new KeyLibraryDisclosureEvent(Guid.NewGuid(), now, id, "keys", copyAccess.PersonId,
                copyAccess.DeviceFingerprint, customer, keyId, 1, 1, verified.Checkpoint, "copy-requested");
            KeyLibraryDisclosureAudit.Record(auditDirectory, protector, audit);
            var bytes = File.ReadAllBytes(Path.Combine(auditDirectory, audit.EventId.ToString("N") + ".audit.bin"));
            var raw = protector.Unprotect(bytes);
            if (KeyLibrarySyncWire.Read<KeyLibraryDisclosureEvent>(raw, 64 * 1024) != audit ||
                System.Text.Encoding.UTF8.GetString(raw).Contains(secret, StringComparison.Ordinal))
                throw new Exception("Disclosure evidence contained secret data or wrong attribution.");
            Reject<ConcurrentFileChangeException>(() => KeyLibraryDisclosureAudit.Record(auditDirectory, protector, audit));
            Reject<InvalidDataException>(() => KeyLibraryDisclosureAudit.Record(auditDirectory, protector,
                audit with { EventId = Guid.NewGuid(), Operation = "unknown" }));
            // Signed outbox and central storage: a lost response must not
            // duplicate events or discard the pending report.
            var outbox = Path.Combine(directory, "outbox");
            var central = new CentralKeyLibraryAuditStore(Path.Combine(directory, "central-audit"));
            var signedAudit = KeyLibraryAuditSync.Sign(audit, copy);
            Reject<CryptographicException>(() => KeyLibraryAuditSync.Verify(signedAudit, view));
            Reject<CryptographicException>(() => central.Accept(signedAudit, view, id, "keys", verified, now));
            var damaged = signedAudit with { Signature = new byte[signedAudit.Signature.Length] };
            Reject<CryptographicException>(() => central.Accept(damaged, copy, id, "keys", verified, now));
            var receipt = central.Accept(signedAudit, copy, id, "keys", verified, now);
            var restarted = new CentralKeyLibraryAuditStore(Path.Combine(directory, "central-audit"));
            if (restarted.Accept(signedAudit, copy, id, "keys", verified, now.AddSeconds(1)) != receipt)
                throw new Exception("Duplicate event did not return original durable receipt.");
            Reject<ConcurrentFileChangeException>(() => central.Accept(
                KeyLibraryAuditSync.Sign(audit with { Operation = "view-requested" }, copy),
                copy, id, "keys", verified, now));
            Reject<CryptographicException>(() => central.Accept(
                KeyLibraryAuditSync.Sign(audit with { EventId = Guid.NewGuid(), PersonId = viewer.Id }, copy),
                copy, id, "keys", verified, now));
            var queued = audit with { EventId = Guid.NewGuid() };
            KeyLibraryDisclosureAudit.RecordSigned(outbox, protector, queued, copy);
            var pendingPath = Path.Combine(outbox, queued.EventId.ToString("N") + ".signed-audit.bin");
            if (KeyLibraryDisclosureAudit.FlushAsync(outbox, protector, view,
                (_, _) => throw new Exception("Other device sent audit")).GetAwaiter().GetResult() != 0)
                throw new Exception("Wrong device drained audit.");
            Reject<IOException>(() => KeyLibraryDisclosureAudit.FlushAsync(outbox, protector, copy,
                (report, token) => { _ = central.Accept(report, copy, id, "keys", verified, now);
                    throw new IOException("Synthetic lost reply"); }).GetAwaiter().GetResult());
            if (!File.Exists(pendingPath)) throw new Exception("Lost response removed pending report.");
            Reject<CryptographicException>(() => KeyLibraryDisclosureAudit.FlushAsync(outbox, protector, copy,
                (_, _) => Task.FromResult(receipt)).GetAwaiter().GetResult());
            if (!File.Exists(pendingPath)) throw new Exception("Wrong acknowledgement removed pending report.");
            var sent = KeyLibraryDisclosureAudit.FlushAsync(outbox, protector, copy,
                (report, _) => Task.FromResult(restarted.Accept(report, copy, id, "keys", verified, now)))
                .GetAwaiter().GetResult();
            if (sent != 1 || File.Exists(pendingPath) ||
                !File.Exists(Path.Combine(outbox, "Sent", Path.GetFileName(pendingPath))) ||
                Directory.GetFiles(Path.Combine(directory, "central-audit"), "*.json").Length != 2)
                throw new Exception("Retry did not archive exactly once after central confirmation.");
            // Read access to the entire audit is a separate administrator-signed
            // capability, bound to a current policy and exact TLS identity.
            var enrollment = new GroupEnrollmentPackage(GroupEnrollmentPackages.Format, 1, id, publicKey, signed);
            var query = new KeyLibraryAuditQuery(KeyLibraryAuditReview.Format, id, verified.Checkpoint,
                copyAccess.DeviceFingerprint, "", 1, now);
            var signedQuery = KeyLibraryAuditReview.Sign(query, authority);
            if (KeyLibraryAuditReview.Verify(signedQuery, enrollment, copy, now) != query)
                throw new Exception("Valid audit query failed.");
            Reject<CryptographicException>(() => KeyLibraryAuditReview.Verify(
                KeyLibraryAuditReview.Sign(query, copyKey), enrollment, copy, now));
            Reject<CryptographicException>(() => KeyLibraryAuditReview.Verify(signedQuery, enrollment, view, now));
            Reject<CryptographicException>(() => KeyLibraryAuditReview.Verify(signedQuery, enrollment, copy, now.AddMinutes(3)));
            Reject<InvalidDataException>(() => KeyLibraryAuditReview.Sign(query with { AfterId = "../bad" }, authority));
            Reject<InvalidDataException>(() => KeyLibraryAuditReview.Sign(query with { Limit = 33 }, authority));
            var centralState = new CentralKeyLibraryStore(Path.Combine(directory, "central-state.json"), id);
            var empty = centralState.Register(enrollment, OfflineGroupTrustStore.AdministratorFingerprint(publicKey));
            var encrypted = File.ReadAllBytes(path);
            var uploadClaim = KeyLibrarySyncTransport.Prepare(enrollment, "keys", empty.CentralRevision,
                empty.CiphertextSha256, 1, encrypted);
            centralState.Accept(KeyLibrarySyncTransport.Sign(uploadClaim, encrypted, authority));
            centralState.AcceptAudit(signedAudit, copy, now);
            centralState.AcceptAudit(KeyLibraryAuditSync.Sign(queued, copy), copy, now);
            Reject<CryptographicException>(() => centralState.ReadAuditPage(
                KeyLibraryAuditReview.Sign(query, copyKey), copy, now));
            Reject<CryptographicException>(() => centralState.ReadAuditPage(signedQuery, recovery, now));
            var page1 = centralState.ReadAuditPage(signedQuery, copy, now);
            KeyLibraryAuditReview.ValidatePage(query, page1);
            if (page1.Records.Length != 1 || page1.NextAfterId is null)
                throw new Exception("Audit pagination failed.");
            var following = query with { AfterId = page1.NextAfterId };
            var page2 = centralState.ReadAuditPage(KeyLibraryAuditReview.Sign(following, authority), copy, now);
            KeyLibraryAuditReview.ValidatePage(following, page2);
            if (page2.Records.Length != 1 || page2.NextAfterId is not null ||
                page1.Records[0].Receipt.EventId == page2.Records[0].Receipt.EventId)
                throw new Exception("Audit pagination returned duplicates or missing events.");
            Reject<CryptographicException>(() => KeyLibraryAuditReview.ValidateRecord(
                page1.Records[0] with { Receipt = page1.Records[0].Receipt with { PayloadSha256 = new string('F', 64) } }, id));
            // Cold central backup: preserve the exact head, accepted audit
            // receipts and replay state, without provisioning a new server.
            var centralHead = centralState.ReadHead();
            var usedDownload = KeyLibraryDownloadAuthorization.Sign(centralHead, copy, now);
            _ = centralState.ReadAuthorizedSnapshot(usedDownload, copy, now);
            var coldWorkspace = Path.Combine(directory, "cold-backups");
            var coldRecovery = Path.Combine(directory, "cold-recovery");
            Directory.CreateDirectory(coldWorkspace);
            Directory.CreateDirectory(coldRecovery);
            var centralSource = Path.Combine(directory, "central-state.json");
            var sourceRevision = ConcurrentFileWriter.Capture(centralSource);
            var invalidRecord = Directory.CreateDirectory(Path.Combine(centralSource + ".audit",
                Guid.NewGuid().ToString("N") + ".json")).FullName;
            Reject<InvalidDataException>(() => centralState.ReadAuditPage(signedQuery, copy, now));
            Reject<InvalidDataException>(() => CentralKeyLibraryBackupService.CreateCold(centralSource,
                coldWorkspace, centralHead, OfflineGroupTrustStore.AdministratorFingerprint(publicKey)));
            Directory.Delete(invalidRecord);
            if (Directory.EnumerateFileSystemEntries(coldWorkspace).Any())
                throw new Exception("Invalid audit entry yielded a partial archive.");
            var storedEvent = KeyLibraryAuditSync.Parse(signedAudit);
            var storedPath = Path.Combine(centralSource + ".audit", storedEvent.EventId.ToString("N") + ".json");
            var storedBytes = File.ReadAllBytes(storedPath);
            var previousReceipt = KeyLibrarySyncWire.Read<AcceptedKeyLibraryAudit>(storedBytes, 64 * 1024);
            File.WriteAllBytes(storedPath, KeyLibrarySyncWire.Write(previousReceipt with
                { Receipt = previousReceipt.Receipt with { AcceptedAt = default } }));
            Reject<CryptographicException>(() => centralState.AcceptAudit(signedAudit, copy, now));
            File.WriteAllBytes(storedPath, storedBytes);
            var cold = CentralKeyLibraryBackupService.CreateCold(centralSource, coldWorkspace,
                centralHead, OfflineGroupTrustStore.AdministratorFingerprint(publicKey));
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.RestoreIsolated(
                cold.Directory, coldRecovery, cold.Reference, centralHead with { CentralRevision = centralHead.CentralRevision + 1 }));
            if (CentralKeyLibraryBackupService.VerifyCold(cold.Directory, cold.Reference) != 2 ||
                Directory.EnumerateFileSystemEntries(coldRecovery).Any())
                throw new Exception("Read-only cold verification missed audit records or created a restore.");
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.VerifyCold(cold.Directory,
                cold.Reference with { ManifestSha256 = new string('0', 64) }));
            cold = CheckWindowsPublication(cold, Directory.CreateDirectory(Path.Combine(directory, "publication")).FullName);
            var restoredCold = CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, coldRecovery,
                cold.Reference, centralHead);
            var restoredState = Path.Combine(restoredCold.Directory, "central-state.json");
            var restoredCenter = new CentralKeyLibraryStore(restoredState, id);
            if (cold.AuditCount != 2 || restoredCold.AuditCount != 2 ||
                restoredCenter.ReadHead() != centralHead ||
                ConcurrentFileWriter.Capture(restoredState) != sourceRevision ||
                !File.Exists(Path.Combine(restoredCold.Directory, "NOT-ACTIVATED.json")))
                throw new Exception("Cold restore lost central state, exact revision or audit.");
            Reject<CryptographicException>(() => restoredCenter.ReadAuthorizedSnapshot(usedDownload, copy, now));
            var restoredPage = restoredCenter.ReadAuditPage(signedQuery, copy, now);
            if (restoredPage.Records.Single().Receipt != page1.Records.Single().Receipt ||
                restoredCenter.ReadAuditPage(KeyLibraryAuditReview.Sign(following, authority), copy, now)
                    .Records.Single().Receipt != page2.Records.Single().Receipt)
                throw new Exception("Cold restore lost accepted audit receipts.");
            if (restoredCenter.AcceptAudit(signedAudit, copy, now) !=
                centralState.AcceptAudit(signedAudit, copy, now))
                throw new Exception("Restored audit lost duplicate-event protection.");
            // Startup does not bootstrap a lost server or open a recovery folder.
            Reject<InvalidOperationException>(() => CentralKeyLibraryStartup.OpenExisting(
                restoredState, id));
            var absent = Path.Combine(directory, "absent-server.json");
            Reject<FileNotFoundException>(() => CentralKeyLibraryStartup.OpenExisting(absent, id));
            if (File.Exists(absent)) throw new Exception("Normal startup silently created central state.");
            Reject<IOException>(() => CentralKeyLibraryStartup.BootstrapNew(centralSource, id,
                enrollment, OfflineGroupTrustStore.AdministratorFingerprint(publicKey)));
            var targetState = Path.Combine(directory, "operational-replacement", "central-state.json");
            var tlsPin = CertificateVaultService.Fingerprint(copy); // synthetic pin
            var activation = new CentralKeyLibraryActivationClaim(CentralKeyLibraryActivation.Format,
                Guid.NewGuid(), cold.Reference, targetState, tlsPin, now, now.AddMinutes(15));
            var approval = CentralKeyLibraryActivation.Sign(activation, authority);
            var pin = OfflineGroupTrustStore.AdministratorFingerprint(publicKey);
            var marker = Path.Combine(restoredCold.Directory, "NOT-ACTIVATED.json");
            var originalMarker = File.ReadAllBytes(marker);
            var cleanRoot = Directory.CreateDirectory(Path.Combine(directory, "unreserved-volume")).FullName;
            using (var fresh = CentralKeyLibraryVolumeSession.Acquire(cleanRoot, id))
            {
                var firstApproval = CentralKeyLibraryActivation.Sign(activation with
                    { RequestId = Guid.NewGuid(), TargetStatePath = fresh.StatePath }, authority);
                Reject<IOException>(() => fresh.Restore(cold.Directory, firstApproval, pin, tlsPin, now));
                File.WriteAllBytes(marker, KeyLibrarySyncWire.Write(new
                {
                    Status = "CentralColdRecoveryNotActivated",
                    Reference = cold.Reference with { ManifestSha256 = new string('F', 64) },
                    AuditCount = restoredCold.AuditCount
                }));
                Reject<CryptographicException>(() => fresh.Restore(restoredCold.Directory, firstApproval, pin, tlsPin, now));
                Reject<CryptographicException>(() => CentralKeyLibraryBackupService.ActivateRecovered(
                    restoredCold.Directory, targetState, approval, pin, tlsPin, now));
                if (File.Exists(Path.Combine(cleanRoot, "CENTRAL-VOLUME.json")) ||
                    Directory.Exists(Path.GetDirectoryName(fresh.StatePath)) || Directory.Exists(Path.GetDirectoryName(targetState)))
                    throw new Exception("Unverified recovery marked or activated the destination.");
                File.WriteAllBytes(marker, originalMarker);
            }
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.ActivateRecovered(
                restoredCold.Directory, targetState, CentralKeyLibraryActivation.Sign(activation, copyKey), pin, tlsPin, now));
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.ActivateRecovered(
                restoredCold.Directory, targetState, approval, pin, new string('F', 64), now));
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.ActivateRecovered(
                restoredCold.Directory, targetState, approval, pin, tlsPin, now.AddMinutes(16)));
            if (Directory.Exists(Path.GetDirectoryName(targetState)))
                throw new Exception("Rejected activation published operational state.");
            CentralKeyLibraryBackupService.ActivateRecovered(restoredCold.Directory, targetState,
                approval, pin, tlsPin, now);
            using (CentralKeyLibraryStartup.AcquireLease(targetState))
            {
                Reject<IOException>(() => CentralKeyLibraryStartup.AcquireLease(targetState));
                var operational = CentralKeyLibraryStartup.OpenExisting(targetState, id);
                if (operational.ReadHead() != centralHead ||
                    ConcurrentFileWriter.Capture(targetState) != sourceRevision ||
                    !File.Exists(Path.Combine(Path.GetDirectoryName(targetState)!, "CENTRAL-ACTIVATION.json")))
                    throw new Exception("Activated central state did not retain exact revision.");
                Reject<CryptographicException>(() => operational.ReadAuthorizedSnapshot(usedDownload, copy, now));
            }
            Reject<IOException>(() => CentralKeyLibraryBackupService.ActivateRecovered(
                restoredCold.Directory, targetState, approval, pin, tlsPin, now));
            if (!File.Exists(Path.Combine(restoredCold.Directory, "NOT-ACTIVATED.json")))
                throw new Exception("Activation changed the isolated source.");

            // The common volume lease is outside live state. Normal startup
            // cannot bootstrap, and deleting live state cannot clear reservation.
            var volumeRoot = Path.Combine(directory, "synthetic-volume");
            Directory.CreateDirectory(volumeRoot);
            string volumeState;
            using (var volume = CentralKeyLibraryVolumeSession.Acquire(volumeRoot, id))
            {
                volumeState = volume.StatePath;
                Reject<FileNotFoundException>(() => volume.OpenExisting());
                Reject<IOException>(() => CentralKeyLibraryVolumeSession.Acquire(volumeRoot, id));
                Reject<InvalidOperationException>(() => volume.Bootstrap(enrollment, pin, false));
                Reject<CryptographicException>(() => volume.Bootstrap(enrollment, new string('F', 64), true));
                if (File.Exists(Path.Combine(volumeRoot, "CENTRAL-VOLUME.json")))
                    throw new Exception("Rejected bootstrap reserved a volume.");
                volume.Bootstrap(enrollment, pin, true);
                if (volume.OpenExisting().ReadHead().CentralRevision != 0)
                    throw new Exception("First provisioning did not register an empty central state.");
                Reject<InvalidOperationException>(() => volume.Bootstrap(enrollment, pin, true));
                Reject<IOException>(() => volume.Restore(restoredCold.Directory, approval, pin, tlsPin, now));
            }
            // Simulated loss of the live directory, but not the independent
            // volume marker. Preserve all synthetic original backup inputs.
            Directory.Move(Path.GetDirectoryName(volumeState)!, Path.Combine(volumeRoot, "lost-live"));
            using (var volume = CentralKeyLibraryVolumeSession.Acquire(volumeRoot, id))
            {
                Reject<InvalidOperationException>(() => volume.Bootstrap(enrollment, pin, true));
                Reject<IOException>(() => volume.OpenExisting());
                var volumeClaim = activation with { RequestId = Guid.NewGuid(), TargetStatePath = volume.StatePath };
                var volumeApproval = CentralKeyLibraryActivation.Sign(volumeClaim, authority);
                Reject<CryptographicException>(() => volume.Restore(restoredCold.Directory, approval, pin, tlsPin, now));
                Reject<CryptographicException>(() => volume.Restore(restoredCold.Directory, volumeApproval, pin, tlsPin, now.AddMinutes(16)));
                volume.Restore(restoredCold.Directory, volumeApproval, pin, tlsPin, now);
                if (volume.OpenExisting().ReadHead() != centralHead ||
                    ConcurrentFileWriter.Capture(volume.StatePath) != sourceRevision)
                    throw new Exception("Volume maintenance did not restore the exact central state.");
            }
            using (var wrongVolume = CentralKeyLibraryVolumeSession.Acquire(volumeRoot, Guid.NewGuid()))
                Reject<CryptographicException>(() => wrongVolume.OpenExisting());
            using (var restartedVolume = CentralKeyLibraryVolumeSession.Acquire(volumeRoot, id))
                if (restartedVolume.OpenExisting().ReadHead() != centralHead)
                    throw new Exception("Service restart did not open restored volume.");

            using (var backupVolume = CentralKeyLibraryVolumeSession.Acquire(volumeRoot, id))
            {
                var beforeBackup = ConcurrentFileWriter.Capture(backupVolume.StatePath);
                Reject<IOException>(() => backupVolume.CreateColdBackup(centralHead, pin));
                Directory.CreateDirectory(Path.Combine(volumeRoot, "backups"));
                Reject<CryptographicException>(() => backupVolume.CreateColdBackup(
                    centralHead with { CentralRevision = centralHead.CentralRevision + 1 }, pin));
                Reject<CryptographicException>(() => backupVolume.CreateColdBackup(centralHead, new string('F', 64)));
                if (Directory.EnumerateFileSystemEntries(Path.Combine(volumeRoot, "backups")).Any())
                    throw new Exception("Rejected volume backup created output.");
                var volumeBackup = backupVolume.CreateColdBackup(centralHead, pin);
                var backupReceipt = KeyLibrarySyncWire.Read<CentralKeyLibraryBackupReference>(
                    File.ReadAllBytes(volumeBackup.Directory + ".reference.json"), KeyLibrarySyncWire.MaximumMetadataBytes);
                if (backupReceipt != volumeBackup.Reference ||
                    CentralKeyLibraryBackupService.VerifyCold(volumeBackup.Directory, backupReceipt) != 2 ||
                    ConcurrentFileWriter.Capture(backupVolume.StatePath) != beforeBackup)
                    throw new Exception("Volume backup changed live data or lost its separately exportable reference.");
            }

            var backupAudit = Directory.GetFiles(Path.Combine(cold.Directory, "central-state.json.audit"), "*.json").First();
            File.Delete(backupAudit);
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.VerifyCold(cold.Directory, cold.Reference));
            Reject<CryptographicException>(() => CentralKeyLibraryBackupService.RestoreIsolated(
                cold.Directory, coldRecovery, cold.Reference, centralHead));
            if (ConcurrentFileWriter.Capture(centralSource) != sourceRevision ||
                Directory.GetDirectories(coldRecovery).Length != 1)
                throw new Exception("Cold recovery changed the live source or published a failed restore.");

            var localReview = KeyLibraryDisclosureAudit.ReadLocal(outbox, protector, verified);
            if (localReview.Records.Length != 1 || !localReview.Records[0].Archived ||
                !localReview.Records[0].SignatureVerified || localReview.InvalidCount != 0)
                throw new Exception("Local archived review failed.");
            KeyLibraryDisclosureAudit.RecordSigned(outbox, protector, audit with { EventId = Guid.NewGuid() }, copy);
            var limited = KeyLibraryDisclosureAudit.ReadLocal(outbox, protector, verified, 1);
            if (!limited.Truncated || limited.Records.Length != 1)
                throw new Exception("Local audit review limit was ignored.");
            // A signed permission reduction must prevent further application reads.
            var next = policy with { Revision = 2, People = [viewer, copier with { AllowKeyLibraryCopy = false }, plain] };
            var updated = new GroupEnrollmentPackage(GroupEnrollmentPackages.Format, 1, id,
                publicKey, OfflineGroupPolicyService.Sign(next, authority));
            Reject<CryptographicException>(() => KeyLibraryAuditReview.Verify(signedQuery, updated, copy, now));
            trust.AcceptPackageUpdate(updated, verified.Checkpoint);
            Reject<CryptographicException>(() => Read(copy, true));
            Reject<ConcurrentFileChangeException>(() => Read(copy, false));
            Reject<CryptographicException>(() => Manage(copy, true));
            Reject<ConcurrentFileChangeException>(() => Manage(copy, false));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static CentralKeyLibraryBackupResult CheckWindowsPublication(
        CentralKeyLibraryBackupResult cold, string workspace)
    {
        if (!OperatingSystem.IsWindows()) return cold;
        var destination = Path.Combine(workspace, "published");
        static FileStream Hold(string source) => File.Open(Path.Combine(source, "CENTRAL-BACKUP.json"),
            FileMode.Open, FileAccess.Read, FileShare.Read);
        void Move(CentralKeyLibraryBackupResult source, bool isolated, Action<int> wait) =>
            CentralKeyLibraryBackupService.MovePreparedDirectory(source.Directory, destination,
                (source.Reference, source.AuditCount), isolated, wait);

        // A child handle without FILE_SHARE_DELETE blocks the parent rename on Windows.
        // Control when it closes instead of racing a timer or injecting a fake move.
        int waits = 0;
        using (var held = Hold(cold.Directory))
        {
            Reject<IOException>(() => Move(cold, false, _ => waits++));
            if (waits != 2 || Path.Exists(destination))
                throw new Exception("A persistent Windows lock was not bounded or published a partial backup.");
        }
        var copy = CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, workspace,
            cold.Reference, cold.Reference.Head);
        using (var held = Hold(copy.Directory))
            Reject<IOException>(() => Move(copy, true, _ =>
            {
                held.Dispose();
                File.Delete(Path.Combine(copy.Directory, "NOT-ACTIVATED.json"));
            }));
        if (Path.Exists(destination) || File.Exists(Path.Combine(copy.Directory, "NOT-ACTIVATED.json")))
            throw new Exception("Did not reject a restore after loss of the isolation marker.");
        copy = CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, workspace,
            cold.Reference, cold.Reference.Head);
        using (var held = Hold(copy.Directory))
            Reject<CryptographicException>(() => Move(copy, true, _ =>
            {
                held.Dispose();
                File.AppendAllText(Path.Combine(copy.Directory, "CENTRAL-BACKUP.json"), " ");
            }));
        if (Path.Exists(destination)) throw new Exception("An altered recovery archive was published.");

        copy = CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, workspace,
            cold.Reference, cold.Reference.Head);
        using (var held = Hold(copy.Directory))
            Move(copy, true, _ => held.Dispose());
        CentralKeyLibraryBackupService.RequireIsolatedMarker(destination, cold.Reference, cold.AuditCount);
        if (Directory.Exists(copy.Directory) ||
            CentralKeyLibraryBackupService.VerifyCold(destination, cold.Reference) != cold.AuditCount)
            throw new Exception("Retry did not publish the exact verified restore.");
        Reject<IOException>(() => Move(cold, false, _ => throw new Exception("Existing destination retried.")));
        CentralKeyLibraryBackupService.RequireIsolatedMarker(destination, cold.Reference, cold.AuditCount);

        destination = Path.Combine(Path.GetDirectoryName(cold.Directory)!, "backup");
        using (var held = Hold(cold.Directory))
            Move(cold, false, _ => held.Dispose());
        if (Directory.Exists(cold.Directory) ||
            CentralKeyLibraryBackupService.VerifyCold(destination, cold.Reference) != cold.AuditCount ||
            Path.Exists(Path.Combine(destination, "NOT-ACTIVATED.json")))
            throw new Exception("Retry did not publish the exact verified cold archive.");
        return cold with { Directory = destination };
    }

    private static void Reject<T>(Action operation) where T : Exception
    {
        try { operation(); }
        catch (T) { return; }
        throw new Exception("Unexpectedly accepted disclosure request: " + typeof(T).Name);
    }
}
