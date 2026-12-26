using RFiDGear.Builder.SyncServer;

internal static class FargateHostingTests
{
    public static void Verify()
    {
        const string path = "/var/lib/sieencode/live/central-state.json";
        const string mount = "/var/lib/sieencode";
        const string root = "28 1 0:80 / / rw,relatime - overlay overlay rw";
        const string nfs = "32 28 0:81 / " + mount + " rw,nosuid shared:5 - nfs4 localhost:/ rw,vers=4.1";
        const string secondary = "33 28 0:82 / " + mount + "/live rw - tmpfs tmpfs rw";

        if (FargateHosting.StatePath != path ||
            !FargateHosting.RequiresPersistentMount("fargate", path, "existing") ||
            FargateHosting.RequiresPersistentMount("local", "local-state.json", "existing"))
            throw new Exception("Service and local profiles are not separate.");
        foreach (var mode in new[] { "bootstrap", "restore", "backup" })
        {
            if (!FargateHosting.RequiresPersistentMount("fargate-maintenance", path, mode))
                throw new Exception("Maintenance is missing its storage check.");
            Reject("fargate", path, mode);
            Reject("fargate-maintenance", "/tmp/central-state.json", mode);
        }
        Reject("fargate-maintenance", path, "existing");
        Reject("fargate-maintenance", path, "");
        Reject("fargate", "/tmp/central-state.json", "existing");
        Reject("fargate", path, "unknown");
        Reject("Fargate", path, "existing");
        Reject("", path, "existing");
        if (!OperatingSystem.IsLinux())
        {
            var rejected = false;
            try { FargateHosting.Validate("fargate", path, "existing"); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Non-Linux Fargate service allowed.");
        }

        if (!FargateHosting.HasPersistentMount([root, nfs]) ||
            !FargateHosting.HasPersistentMount([nfs.Replace("shared:5 - nfs4", "- nfs"), root]))
            throw new Exception("Valid NFS mount not recognized.");
        string[][] invalid =
        [
            [], [root], [secondary], [nfs.Replace(mount, mount + "-other")],
            [nfs.Replace("nfs4", "overlay")], [nfs.Replace("rw,nosuid", "ro,nosuid")],
            [nfs.Replace("rw,vers", "ro,vers")], [nfs.Replace("rw,nosuid", "notrw,nosuid")],
            [nfs[..nfs.IndexOf(" localhost", StringComparison.Ordinal)]],
            [nfs, nfs], [nfs, secondary], [secondary, nfs], [nfs, nfs.Replace("nfs4", "tmpfs")],
            [nfs, secondary.Replace("/live", "/backups")], [nfs.Replace(" - ", " ")]
        ];
        foreach (var table in invalid)
            if (FargateHosting.HasPersistentMount(table))
                throw new Exception("Missing, ambiguous, malformed or read-only mount was accepted.");

        static void Reject(string hosting, string file, string mode)
        {
            try { _ = FargateHosting.RequiresPersistentMount(hosting, file, mode); }
            catch (InvalidOperationException) { return; }
            throw new Exception($"Invalid startup accepted: {hosting}/{mode}.");
        }
    }
}
