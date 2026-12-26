using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;

/// <summary>Opt-in software test. Run the Release harness with "sync-https" after
/// building the Release server. Only a loopback listener and synthetic data.</summary>
internal static class KeyLibraryHttpsIntegrationTests
{
    private const string Group = "keys";

    public static async Task VerifyAsync()
    {
        var root = Directory.CreateTempSubdirectory("SieEncode-https-");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            await ExerciseAsync(root.FullName, timeout.Token);
        }
        finally { root.Delete(recursive: true); }
    }

    private static async Task ExerciseAsync(string root, CancellationToken token)
    {
        var library = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var second = Guid.NewGuid();
        using var authority = RSA.Create(3072);
        var publicKey = authority.ExportSubjectPublicKeyInfo();
        var adminPin = OfflineGroupTrustStore.AdministratorFingerprint(publicKey);
        using var first = Identity("Test A");
        using var other = Identity("Test B");
        using var recovery = Identity("Test Recovery");
        using var tls = Identity("localhost");
        var tlsPin = CertificateVaultService.Fingerprint(tls);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var pfx = tls.Export(X509ContentType.Pfx, password);
        var tlsSource = Convert.ToBase64String(pfx);
        CryptographicOperations.ZeroMemory(pfx);
        var memberA = new OfflineVaultPerson("first", "First", true, [Device(first)]) { AllKeyLibraryCustomers = true };
        var memberB = new OfflineVaultPerson("other", "Other", true, [Device(other)])
            { KeyLibraryCustomers = [customer], AllowKeyLibraryView = true };
        var policy = new OfflineGroupPolicy(OfflineGroupPolicyService.Format, 2, library, 1,
            [new(Group, "Keys", ["first", "other"])])
        {
            CustomerScopesEnabled = true, People = [memberA, memberB], RecoveryDevices = [Device(recovery)]
        };
        GroupEnrollmentPackage Enroll(OfflineGroupPolicy value) => new(GroupEnrollmentPackages.Format, 1,
            library, publicKey, OfflineGroupPolicyService.Sign(value, authority));
        var enrollment = Enroll(policy);
        var enrollmentFile = Path.Combine(root, "enrollment.json");
        File.WriteAllBytes(enrollmentFile, GroupEnrollmentPackages.Write(enrollment));
        var key = new KeyLibraryEntry(customer, Guid.NewGuid(), 1, "Synthetic A", "DF_KEY_AES", "PICC", "Test", KeyLibraryContracts.Active);
        var keyB = key with { CustomerId = second, KeyId = Guid.NewGuid(), Name = "Synthetic B" };
        var catalog = new KeyLibraryVaultPayload(new(library, 1, [key, keyB])
            { Customers = [new(customer, "Synthetic A"), new(second, "Synthetic B")] },
            [new(new(key.KeyId, 1), new string('A', 32)), new(new(keyB.KeyId, 1), new string('B', 32))]);

        SignedKeyLibrarySync Transfer(GroupEnrollmentPackage access, CentralKeyLibraryHead head, KeyLibraryVaultPayload data)
        {
            var bytes = KeyLibrarySyncWire.Write(ScopedKeyLibraryVault.Protect(data, access, authority, Group, DateTimeOffset.UtcNow));
            return KeyLibrarySyncTransport.Sign(KeyLibrarySyncTransport.Prepare(access, Group,
                head.CentralRevision, head.CiphertextSha256, data.Catalog.Revision, bytes), bytes, authority);
        }

        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        var statePath = Path.Combine(Folder("original"), "central-state.json");
        var options = new Dictionary<string, string>
        {
            ["HOSTING"] = "local", ["LIBRARY_ID"] = library.ToString("D"), ["STATE_FILE"] = statePath,
            ["TLS_PFX_BASE64"] = tlsSource, ["TLS_PASSWORD"] = password, ["START_MODE"] = "bootstrap",
            ["BOOTSTRAP_ADMIN_FINGERPRINT"] = adminPin, ["BOOTSTRAP_ENROLLMENT_FILE"] = enrollmentFile
        };
        var local = new Workstation(Folder("client-a"), enrollment, adminPin);
        var limited = new Workstation(Folder("client-b"), enrollment, adminPin);
        var memberFingerprint = CertificateVaultService.Fingerprint(other);
        CentralKeyLibraryHead confirmed;
        SignedKeyLibraryDownload replay;
        KeyLibraryAuditReceipt receipt;
        Uri stoppedService;
        using (var original = await Host.StartAsync(root, options, token))
        {
            using var a = new KeyLibraryHttpsTransport(original.Uri, library, tlsPin, first);
            using var b = new KeyLibraryHttpsTransport(original.Uri, library, tlsPin, other);
            var empty = await a.ReadHeadAsync(token);
            if (empty.CentralRevision != 0 || empty.LibraryId != library) throw new Exception("Unexpected initial state.");
            using var wrongPin = new KeyLibraryHttpsTransport(original.Uri, library, new string('0', 64), first);
            await RejectAsync<HttpRequestException>(() => wrongPin.ReadHeadAsync(token));
            using var recoveryOnly = new KeyLibraryHttpsTransport(original.Uri, library, tlsPin, recovery);
            await RejectAsync<HttpRequestException>(() => recoveryOnly.ReadHeadAsync(token));
            using var anonymous = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                    cert is not null && CertificateVaultService.Fingerprint(cert) == tlsPin
            });
            await RejectAsync<HttpRequestException>(() => anonymous.GetAsync(
                new Uri(original.Uri, $"v1/libraries/{library}/head"), token));
            if (await a.ReadHeadAsync(token) != empty) throw new Exception("Unauthenticated initial state changed.");
            var transfer = Transfer(enrollment, empty, catalog);
            await RejectAsync<CryptographicException>(() => b.UploadAsync(transfer, token));
            if (await a.ReadHeadAsync(token) != empty) throw new Exception("Partial access changed the initial central state.");
            var firstHead = await a.UploadAsync(transfer, token);
            await RejectAsync<ConcurrentFileChangeException>(() => a.UploadAsync(transfer, token));
            if (await b.ReadHeadAsync(token) != firstHead) throw new Exception("Central revision mismatch.");
            var proof = KeyLibraryDownloadAuthorization.Sign(firstHead, first, DateTimeOffset.UtcNow);
            await RejectAsync<CryptographicException>(() => b.DownloadAsync(proof, token));
            var snapshot = await a.DownloadSnapshotAsync(proof, token);
            if (snapshot.Head != firstHead || !snapshot.Transfer.EncryptedVault.SequenceEqual(transfer.EncryptedVault))
                throw new Exception("Inconsistent authenticated snapshot.");
            await RejectAsync<CryptographicException>(() => a.DownloadAsync(proof, token));
            // Both members are authorized for the same head. Distinct signed
            // nonces must not contend as if one client had edited the catalog.
            var requests = Enumerable.Range(0, 4).Select(index =>
                (Transport: index % 2 == 0 ? a : b,
                 Proof: KeyLibraryDownloadAuthorization.Sign(firstHead, index % 2 == 0 ? first : other,
                    DateTimeOffset.UtcNow))).ToArray();
            var replies = await Task.WhenAll(requests.Select(q => q.Transport.DownloadAsync(q.Proof, token)));
            if (replies.Any(r => !r.EncryptedVault.SequenceEqual(transfer.EncryptedVault)))
                throw new Exception("Parallel members received different central snapshots.");
            foreach (var request in requests)
                await RejectAsync<CryptographicException>(() => request.Transport.DownloadAsync(request.Proof, token));
            await local.ReceiveAsync(a, first, firstHead, 2, token);
            await limited.ReceiveAsync(b, other, firstHead, 1, token);
            // Even the no-download path must bind mTLS to the device opening the Vault.
            await RejectAsync<CryptographicException>(() => limited.ReceiveAsync(a, other, firstHead, 1, token));
            using var wrongLibrary = new KeyLibraryHttpsTransport(original.Uri, Guid.NewGuid(), tlsPin, other);
            await RejectAsync<CryptographicException>(() => limited.ReceiveAsync(wrongLibrary, other, firstHead, 1, token));
            limited.RequireOffline(firstHead, other, 1);
            Console.WriteLine("PASS mTLS, pin, CAS, device binding, replay, two scoped offline libraries");

            var report = KeyLibraryAuditSync.Sign(new(Guid.NewGuid(), DateTimeOffset.UtcNow, library, Group,
                memberB.Id, memberFingerprint, customer, key.KeyId, 1, 1, firstHead.Policy, "view-requested"), other);
            await RejectAsync<CryptographicException>(() => a.SubmitAuditAsync(report, token));
            receipt = await b.SubmitAuditAsync(report, token);
            if (await b.SubmitAuditAsync(report, token) != receipt) throw new Exception("Duplicate audit.");
            var nextCatalog = KeyLibraryEditing.AddCustomer(catalog, "Synthetic C").Next;
            var nextTransfer = Transfer(enrollment, firstHead, nextCatalog);
            await RejectAsync<CryptographicException>(() => b.UploadAsync(nextTransfer, token));
            async Task<CentralKeyLibraryHead?> TryCommitAsync(SignedKeyLibrarySync signed)
            {
                try { return await a.UploadAsync(signed, token); }
                catch (ConcurrentFileChangeException) { return null; }
            }
            var differentCiphertext = Transfer(enrollment, firstHead, nextCatalog);
            var commits = await Task.WhenAll(TryCommitAsync(nextTransfer), TryCommitAsync(differentCiphertext));
            var advanced = commits.Single(h => h is not null)!;
            if (advanced.CentralRevision != firstHead.CentralRevision + 1 || advanced != await a.ReadHeadAsync(token) ||
                advanced.CiphertextSha256 != KeyLibrarySyncTransport.CiphertextSha256(
                    (commits[0] is not null ? nextTransfer : differentCiphertext).EncryptedVault))
                throw new Exception("Concurrent CAS did not select exactly one signed snapshot.");
            Console.WriteLine("PASS parallel authorized reads, replay denial and exactly one competing writer");
            await limited.ReceiveAsync(b, other, advanced, 1, token);
            using var invalidServer = new KeyLibraryHttpsTransport(original.Uri, library, new string('0', 64), other);
            if (await limited.CanFallBackAsync(invalidServer, other, advanced, token))
                throw new Exception("Server pin rejection treated as offline.");
            var revoked = Enroll(policy with { Revision = 2, People = [memberA], Groups = [new(Group, "Keys", ["first"])] });
            var change = new SignedKeyLibraryPolicyTransition(revoked, Transfer(revoked, advanced, nextCatalog));
            await RejectAsync<CryptographicException>(() => b.ChangePolicyAsync(change, token));
            var issuer = new Workstation(Folder("issuer"), enrollment, adminPin);
            await issuer.ReceiveAsync(a, first, advanced, 2, token);
            confirmed = await issuer.ChangeAsync(a, wrongPin, b, first, advanced, change, token);
            await RejectAsync<CryptographicException>(() => b.ReadHeadAsync(token));
            if (await limited.CanFallBackAsync(b, other, advanced, token))
                throw new Exception("HTTP refusal treated as offline.");
            using var fresh = new KeyLibraryHttpsTransport(original.Uri, library, tlsPin, other);
            if (await limited.CanFallBackAsync(fresh, other, advanced, token))
                throw new Exception("Revoked device on fresh connection treated as offline.");
            stoppedService = original.Uri;
            await local.ReceiveAsync(a, first, confirmed, 2, token);
            replay = KeyLibraryDownloadAuthorization.Sign(confirmed, first, DateTimeOffset.UtcNow);
            _ = await a.DownloadAsync(replay, token);
            Console.WriteLine("PASS audit attribution, idempotency, policy transfer and revocation on an existing connection");
        }

        using (var offline = new KeyLibraryHttpsTransport(stoppedService, library, tlsPin, first))
        {
            if (!await local.CanFallBackAsync(offline, first, confirmed, token))
                throw new Exception("A stopped local service prevents offline work.");
            local.RequireOffline(confirmed, first, 2);
            Console.WriteLine("PASS stopped service preserves the last authorized offline catalog");
        }
        Console.WriteLine("PASS pin and revoked device refused without offline fallback on reused and fresh connections");

        // The entire initial server process has exited. Use a separate target and
        // the actual restore startup path, then start the resulting service again.
        var cold = CentralKeyLibraryBackupService.CreateCold(statePath, Folder("cold"), confirmed, adminPin);
        var isolated = CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, Folder("isolated"), cold.Reference, confirmed);
        var target = Path.Combine(root, "replacement", "central-state.json");
        var now = DateTimeOffset.UtcNow;
        var authorization = CentralKeyLibraryActivation.Sign(new(CentralKeyLibraryActivation.Format, Guid.NewGuid(),
            cold.Reference, target, tlsPin, now, now.AddMinutes(10)), authority);
        var approvalFile = Path.Combine(root, "approval.json");
        File.WriteAllBytes(approvalFile, KeyLibrarySyncWire.Write(authorization));
        options.Remove("BOOTSTRAP_ADMIN_FINGERPRINT");
        options.Remove("BOOTSTRAP_ENROLLMENT_FILE");
        options["STATE_FILE"] = target;
        options["RECOVERY_APPROVAL_FILE"] = approvalFile;
        options["RECOVERY_DIRECTORY"] = isolated.Directory;
        options["RECOVERY_ADMIN_FINGERPRINT"] = adminPin;
        var tlsFile = Path.Combine(root, "synthetic.pfx");
        var fileBytes = Convert.FromBase64String(tlsSource);
        try { File.WriteAllBytes(tlsFile, fileBytes); }
        finally { CryptographicOperations.ZeroMemory(fileBytes); }
        options.Remove("TLS_PFX_BASE64");
        options["TLS_PFX"] = tlsFile;
        foreach (var mode in new[] { "restore", "existing" })
        {
            options["START_MODE"] = mode;
            using var host = await Host.StartAsync(root, options, token);
            using var a = new KeyLibraryHttpsTransport(host.Uri, library, tlsPin, first);
            if (await a.ReadHeadAsync(token) != confirmed) throw new Exception("Head changed at " + mode);
            await RejectAsync<CryptographicException>(() => a.DownloadAsync(replay, token));
            var query = new KeyLibraryAuditQuery(KeyLibraryAuditReview.Format, library, confirmed.Policy,
                CertificateVaultService.Fingerprint(first), "", 10, DateTimeOffset.UtcNow);
            var page = await a.ReadAuditPageAsync(KeyLibraryAuditReview.Sign(query, authority), token);
            KeyLibraryAuditReview.ValidatePage(query, page);
            if (page.Records.Single().Receipt != receipt) throw new Exception("Audit changed at " + mode);
            await local.ReceiveAsync(a, first, confirmed, 2, token);
            Console.WriteLine("PASS " + mode + " with exact head, replay protection, audit and client state");
        }
    }

    private sealed class Workstation
    {
        private readonly string path;
        private readonly OfflineGroupTrustStore trust;
        private readonly CentralKeyLibraryCursorStore cursor;
        private readonly KeyLibraryPolicyTransitionJournal journal;

        internal Workstation(string directory, GroupEnrollmentPackage enrollment, string pin)
        {
            var protection = new OfflineGroupTrustTests.TestProtection();
            var id = enrollment.LibraryId;
            path = Path.Combine(directory, "vault");
            trust = new(Path.Combine(directory, "trust"), id, protection);
            trust.Enroll(enrollment.AdministratorPublicKey, pin, enrollment.Policy);
            cursor = new(Path.Combine(directory, "cursor"), id, protection);
            journal = new(Path.Combine(directory, "journal"), id, path, protection);
        }

        internal async Task<CentralKeyLibraryHead> ChangeAsync(KeyLibraryHttpsTransport transport,
            KeyLibraryHttpsTransport differentPin, KeyLibraryHttpsTransport differentDevice, X509Certificate2 device,
            CentralKeyLibraryHead previous, SignedKeyLibraryPolicyTransition change, CancellationToken token)
        {
            journal.Stage(trust, cursor, previous, change, device, true, transport.Endpoint);
            foreach (var other in new[] { differentPin, differentDevice })
                await RejectAsync<CryptographicException>(() => journal.ResumeAsync(other, trust, cursor, device, token));
            if (!journal.HasPending || cursor.ReadReconciledHead() != previous ||
                await transport.ReadHeadAsync(token) != previous)
                throw new Exception("Unapproved endpoint or device altered a staged policy change.");
            var result = await journal.ResumeAsync(transport, trust, cursor, device, token);
            if (journal.HasPending || cursor.ReadReconciledHead() != result ||
                KeyLibraryMergeReferenceStore.Find(path, result) is null)
                throw new Exception("Issuer did not complete the exact policy change.");
            return result;
        }

        internal async Task ReceiveAsync(KeyLibraryHttpsTransport transport, X509Certificate2 device,
            CentralKeyLibraryHead expected, int count, CancellationToken token)
        {
            await KeyLibraryAutomaticSync.SynchronizeMemberAsync(transport, path, trust, cursor, journal, Group, device, token);
            RequireOffline(expected, device, count);
        }

        internal async Task<bool> CanFallBackAsync(KeyLibraryHttpsTransport transport, X509Certificate2 device,
            CentralKeyLibraryHead expected, CancellationToken token)
        {
            var original = ConcurrentFileWriter.Capture(path);
            try
            {
                await KeyLibraryAutomaticSync.SynchronizeMemberAsync(transport, path, trust, cursor, journal, Group, device, token);
                throw new Exception("Untrusted or unavailable service reported synchronization.");
            }
            catch (KeyLibraryCentralUnavailableException) { return true; }
            catch (HttpRequestException) { return false; }
            catch (CryptographicException) { return false; }
            finally
            {
                if (ConcurrentFileWriter.Capture(path) != original || cursor.ReadReconciledHead() != expected ||
                    trust.LoadOffline().Checkpoint != expected.Policy || journal.HasPending)
                    throw new Exception("A refused request changed a confirmed workstation.");
            }
        }

        internal void RequireOffline(CentralKeyLibraryHead expected, X509Certificate2 device, int count)
        {
            var opened = KeyLibraryVaultStore.Load(path, trust, Group, [device]);
            if (cursor.ReadReconciledHead() != expected || opened.Secrets.Length != count ||
                opened.Catalog.Revision != expected.CatalogRevision || journal.HasPending ||
                KeyLibraryMergeReferenceStore.Find(path, expected) is null)
                throw new Exception("Offline scope or reconciled state differs from the accepted catalog.");
        }
    }

    private static async Task RejectAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static OfflineVaultDevice Device(X509Certificate2 cert) =>
        new(cert.Subject, CertificateVaultService.Fingerprint(cert), Convert.ToBase64String(cert.RawData), true);

    private static X509Certificate2 Identity(string label)
    {
        using var key = RSA.Create(3072);
        var request = new CertificateRequest("CN=" + label, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        var now = DateTimeOffset.UtcNow;
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        var pfx = certificate.Export(X509ContentType.Pfx);
        try { return new X509Certificate2(pfx, (string?)null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable); }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }

    private sealed class Host(Process process, Uri uri) : IDisposable
    {
        public Uri Uri { get; } = uri;

        public static async Task<Host> StartAsync(string directory, Dictionary<string, string> options, CancellationToken token)
        {
            var dll = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src",
                "RFiDGear.Builder.SyncServer/bin/Release/net8.0/RFiDGear.Builder.SyncServer.dll"));
            if (!File.Exists(dll)) throw new FileNotFoundException("Build the Release server first.", dll);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.ArgumentList.Add(dll);
            foreach (var name in start.Environment.Keys.Where(k =>
                         k.StartsWith("SIEENCODE_SYNC_", StringComparison.OrdinalIgnoreCase) ||
                         k.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase) ||
                         k.StartsWith("Kestrel__", StringComparison.OrdinalIgnoreCase)).ToArray())
                start.Environment.Remove(name);
            foreach (var pair in options) start.Environment["SIEENCODE_SYNC_" + pair.Key] = pair.Value;
            start.Environment["SIEENCODE_SYNC_PORT"] = port.ToString();
            start.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            var host = new Host(process, new Uri($"https://127.0.0.1:{port}/"));
            var listening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data?.Contains("Now listening on: " + host.Uri.GetLeftPart(UriPartial.Authority),
                    StringComparison.Ordinal) == true) listening.TrySetResult();
            };
            process.Exited += (_, _) => listening.TrySetException(new Exception("Test service exited before binding loopback."));
            if (!process.Start()) throw new Exception("Could not launch the local test service.");
            try
            {
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                await listening.Task.WaitAsync(TimeSpan.FromSeconds(25), token);
                return host;
            }
            catch { host.Dispose(); throw; }
        }

        public void Dispose()
        {
            if (!process.HasExited) process.Kill();
            if (!process.WaitForExit(10000)) throw new TimeoutException("Test service failed to exit.");
            process.Dispose();
        }
    }
}
