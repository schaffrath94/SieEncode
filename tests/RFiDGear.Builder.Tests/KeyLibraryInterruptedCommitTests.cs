using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using RFiDGear.Builder.Core;

internal static partial class KeyLibraryHttpsIntegrationTests
{
    // Kill only our child holding the real store lease. It has no private TLS
    // identity. The unmodified HTTPS service reopens the state after each exit.
    private const string InterruptedDirectory = "interrupted-writer";
    private const string StateFile = "central-state.json";

    private static async Task VerifyInterruptedChangeAsync(string root, Dictionary<string, string> existing,
        GroupEnrollmentPackage enrollment, string adminPin, X509Certificate2 first, X509Certificate2 other,
        string tlsPin, RSA authority, SignedKeyLibrarySync initial, SignedKeyLibraryAudit report,
        SignedKeyLibraryPolicyTransition change, CancellationToken token)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, InterruptedDirectory)).FullName;
        var path = Path.Combine(folder, StateFile);
        var library = enrollment.LibraryId;
        var restart = new Dictionary<string, string>(existing) { ["STATE_FILE"] = path };
        CentralKeyLibraryHead previous;
        KeyLibraryAuditReceipt receipt;
        SignedKeyLibraryDownload used;
        using (CentralKeyLibraryStartup.AcquireLease(path))
        {
            var store = CentralKeyLibraryStartup.BootstrapNew(path, library, enrollment, adminPin);
            previous = store.Accept(initial, first, DateTimeOffset.UtcNow);
            receipt = store.AcceptAudit(report, other, DateTimeOffset.UtcNow);
            used = KeyLibraryDownloadAuthorization.Sign(previous, first, DateTimeOffset.UtcNow);
            _ = store.ReadAuthorizedSnapshot(used, first, DateTimeOffset.UtcNow);
        }
        var claim = KeyLibraryPolicyTransition.Verify(change, enrollment, previous);
        var next = previous with
        {
            CentralRevision = checked(previous.CentralRevision + 1),
            CiphertextSha256 = claim.NextCiphertextSha256,
            Policy = GroupEnrollmentPackages.Validate(change.Enrollment).Checkpoint
        };
        var baseline = ConcurrentFileWriter.Capture(path);
        var candidate = FileRevision.Missing;
        // Only a public test certificate and an already signed, encrypted change.
        File.WriteAllBytes(Path.Combine(folder, "member.cer"), first.RawData);
        File.WriteAllBytes(Path.Combine(folder, "change.json"), KeyLibrarySyncWire.Write(change));
        foreach (var before in new[] { true, false })
        {
            await InterruptWriterAsync(folder, before, token);
            // After a killed pre-publication writer a *valid* abandoned draft is
            // present. Neither restart nor backup may promote it on its own.
            var draft = Directory.EnumerateFiles(folder, StateFile + ".tmp-*").Single();
            var expected = before ? previous : next;
            if (before) candidate = ConcurrentFileWriter.Capture(draft);
            if (!candidate.Exists || candidate == baseline || ConcurrentFileWriter.Capture(draft) != candidate ||
                ConcurrentFileWriter.Capture(path) != (before ? baseline : candidate) ||
                CentralKeyLibraryStartup.OpenExisting(draft, library).ReadHead() != next)
                throw new Exception("Interrupted save did not preserve the exact old and new states.");
            using (CentralKeyLibraryStartup.AcquireLease(path))
            {
                var store = CentralKeyLibraryStartup.OpenExisting(path, library);
                if (store.ReadHead() != expected || !store.IsAuthorizedTlsMember(first, DateTimeOffset.UtcNow) ||
                    store.IsAuthorizedTlsMember(other, DateTimeOffset.UtcNow) != before)
                    throw new Exception("Active policy and encrypted state disagree after process exit.");
            }
            VerifyInterruptedBackup(path, root, adminPin, expected, before ? baseline : candidate, before ? next : previous);
            using var restarted = await Host.StartAsync(root, restart, token);
            using var retained = new KeyLibraryHttpsTransport(restarted.Uri, library, tlsPin, first);
            using var removed = new KeyLibraryHttpsTransport(restarted.Uri, library, tlsPin, other);
            if (before)
            {
                if (await removed.ReadHeadAsync(token) != previous)
                    throw new Exception("A staged revocation changed the active directory.");
                await RejectAsync<CryptographicException>(() => retained.DownloadAsync(used, token));
            }
            else
            {
                await RejectAsync<HttpRequestException>(() => removed.ReadHeadAsync(token));
            }
            var heads = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => retained.ReadHeadAsync(token)));
            var query = new KeyLibraryAuditQuery(KeyLibraryAuditReview.Format, library, expected.Policy,
                CertificateVaultService.Fingerprint(first), "", 10, DateTimeOffset.UtcNow);
            var page = await retained.ReadAuditPageAsync(KeyLibraryAuditReview.Sign(query, authority), token);
            KeyLibraryAuditReview.ValidatePage(query, page);
            if (heads.Any(head => head != expected) || page.Records.Single().Receipt != receipt ||
                ConcurrentFileWriter.Capture(path) != (before ? baseline : candidate))
                throw new Exception("Restart changed the active state or its audit record.");
            if (!before)
            {
                var local = Directory.CreateDirectory(Path.Combine(root, "retained-after-interruption")).FullName;
                var client = new Workstation(local, change.Enrollment, adminPin);
                await client.ReceiveAsync(retained, first, next, 2, token);
                if (await retained.ReadHeadAsync(token) != next)
                    throw new Exception("Recovery caused another central revision.");
            }
            Console.WriteLine(before
                ? "PASS writer killed before publication, old state, members, replay denial, audit and cold restore"
                : "PASS writer killed after publication, exact new state, revoked member refused, audit and cold restore");
        }
    }

    private static void VerifyInterruptedBackup(string path, string root, string pin,
        CentralKeyLibraryHead expected, FileRevision active, CentralKeyLibraryHead wrong)
    {
        var backups = Directory.CreateDirectory(Path.Combine(root, "interrupted-backups")).FullName;
        var isolated = Directory.CreateDirectory(Path.Combine(root, "interrupted-restores")).FullName;
        var cold = CentralKeyLibraryBackupService.CreateCold(path, backups, expected, pin);
        var restored = CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, isolated, cold.Reference, expected);
        foreach (var copy in new[] { cold, restored })
        {
            if (copy.Reference.Head != expected || copy.AuditCount != 1 ||
                ConcurrentFileWriter.Capture(Path.Combine(copy.Directory, StateFile)) != active ||
                Directory.EnumerateFiles(copy.Directory, "*.tmp-*", SearchOption.AllDirectories).Any())
                throw new Exception("Recovery included a pending file or lost an accepted record.");
        }
        if (!File.Exists(Path.Combine(restored.Directory, "NOT-ACTIVATED.json")))
            throw new Exception("Isolated recovery lacks its inactive marker.");
        try
        {
            CentralKeyLibraryBackupService.RestoreIsolated(cold.Directory, isolated, cold.Reference, wrong);
            throw new Exception("Restore accepted a different current revision.");
        }
        catch (CryptographicException) { }
    }

    private static async Task InterruptWriterAsync(string directory, bool before, CancellationToken token)
    {
        var path = Path.Combine(directory, StateFile);
        var phase = before ? "before" : "after";
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(typeof(KeyLibraryHttpsIntegrationTests).Assembly.Location);
        start.ArgumentList.Add("sync-test-writer");
        start.ArgumentList.Add(phase);
        foreach (var name in start.Environment.Keys.Where(k =>
                     k.StartsWith("SIEENCODE_SYNC_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(name);
        // Sharing permits the store's reads, but the first rename cannot
        // succeed. The worker stops before the writer's finally removes the draft.
        using var held = before ? File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
        using var worker = Process.Start(start) ?? throw new Exception("Test writer did not start.");
        try
        {
            var ready = await worker.StandardOutput.ReadLineAsync(token).AsTask()
                .WaitAsync(TimeSpan.FromSeconds(20), token);
            if (ready != phase || worker.HasExited)
                throw new Exception("Test writer did not reach the " + phase + " boundary.");
            try
            {
                using var second = CentralKeyLibraryStartup.AcquireLease(path);
                throw new Exception("Test writer did not own the active lease.");
            }
            catch (IOException) { }
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        if (worker.ExitCode is 0 or 2 or 3 or 4) throw new Exception("Test writer returned without a forced exit.");
    }

    // Test executable only. No fault switch or wait point in the shipping server.
    internal static int RunTestWriter(string phase)
    {
        var folder = new DirectoryInfo(Environment.CurrentDirectory);
        if (!OperatingSystem.IsWindows() || !Console.IsInputRedirected || !Console.IsOutputRedirected ||
            phase is not ("before" or "after") || folder.Name != InterruptedDirectory ||
            folder.Parent is not { } root || !root.Name.StartsWith("SieEncode-https-", StringComparison.Ordinal) ||
            !string.Equals(root.Parent?.FullName, Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                StringComparison.OrdinalIgnoreCase) || folder.LinkTarget is not null || root.LinkTarget is not null)
            return 2;
        try
        {
            var change = KeyLibrarySyncWire.Read<SignedKeyLibraryPolicyTransition>(File.ReadAllBytes("change.json"),
                KeyLibrarySyncWire.MaximumEncryptedBytes);
            using var member = new X509Certificate2(File.ReadAllBytes("member.cer"));
            if (member.HasPrivateKey) return 2;
            using var lease = CentralKeyLibraryStartup.AcquireLease(StateFile);
            var store = CentralKeyLibraryStartup.OpenExisting(StateFile, change.Enrollment.LibraryId);
            // Windows denies the replace while the parent holds the destination.
            // Observe the exception inside this child only, before stack unwinding.
            void OnBlockedMove(object? _, FirstChanceExceptionEventArgs args)
            {
                if (args.Exception is not (IOException or UnauthorizedAccessException) ||
                    args.Exception.HResult is not (unchecked((int)0x80070020) or unchecked((int)0x80070005))) return;
                AppDomain.CurrentDomain.FirstChanceException -= OnBlockedMove;
                Pause("before");
            }
            if (phase == "before") AppDomain.CurrentDomain.FirstChanceException += OnBlockedMove;
            _ = store.AcceptPolicyTransition(change, member, DateTimeOffset.UtcNow);
            if (phase == "after") Pause("after");
        }
        catch (Exception) { return 3; }
        return 4; // parent must interrupt us before this point

        static void Pause(string position)
        {
            Console.WriteLine(position);
            Console.Out.Flush();
            Console.ReadLine(); // parent exit closes stdin and unblocks an orphan
        }
    }
}
