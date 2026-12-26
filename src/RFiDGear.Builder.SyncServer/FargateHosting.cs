namespace RFiDGear.Builder.SyncServer;

/// <summary>Fail closed for the planned Linux Fargate/EFS deployment.
/// The mount type check detects accidental ephemeral storage, not AWS
/// identity, access-point permissions, backup freshness or distributed fencing.</summary>
internal static class FargateHosting
{
    internal const string MountPath = "/var/lib/sieencode";
    internal const string StatePath = MountPath + "/live/central-state.json";

    internal static void Validate(string? hosting, string stateFile, string mode)
    {
        if (!RequiresPersistentMount(hosting, stateFile, mode)) return;
        if (!OperatingSystem.IsLinux())
            throw new InvalidOperationException("Fargate-Profil erfordert Linux.");
        if (!HasPersistentMount(File.ReadLines("/proc/self/mountinfo")))
            throw new IOException("Persistentes EFS/NFS-Volume fehlt. Kein Start mit Container-Speicher.");
        if (hosting == "fargate" && !File.Exists(stateFile))
            throw new FileNotFoundException("Fargate-Zentralzustand fehlt. Kein automatischer Bootstrap.", stateFile);
    }

    internal static bool RequiresPersistentMount(string? hosting, string stateFile, string mode)
    {
        if (hosting is null or "local") return false;
        if (hosting is not ("fargate" or "fargate-maintenance"))
            throw new InvalidOperationException("Unbekanntes Hosting-Profil der Zentrale.");
        if (!string.Equals(stateFile, StatePath, StringComparison.Ordinal))
            throw new InvalidOperationException("Fargate-Zustand muss im vorgesehenen persistenten Volume liegen.");
        if (hosting == "fargate" && mode != "existing")
            throw new InvalidOperationException("Regulärer Fargate-Dienst darf weder Bootstrap noch Recovery-Aktivierung ausführen.");
        if (hosting == "fargate-maintenance" && mode is not ("bootstrap" or "restore" or "backup"))
            throw new InvalidOperationException("Fargate-Wartung benötigt einen expliziten einmaligen Auftrag.");
        return true;
    }

    internal static bool HasPersistentMount(IEnumerable<string> lines)
    {
        var found = false;
        foreach (var line in lines)
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 5) continue;
            // Stacked or nested mounts could separate live state, markers,
            // backups and the shared writer lock. Inspect the entire table.
            if (fields[4].StartsWith(MountPath + "/", StringComparison.Ordinal)) return false;
            if (fields[4] != MountPath) continue;
            if (found || fields.Length < 10) return false;
            var separator = Array.IndexOf(fields, "-", 6);
            if (separator < 6 || separator + 4 != fields.Length ||
                fields[separator + 1] is not ("nfs" or "nfs4") ||
                !Writable(fields[5]) || !Writable(fields[separator + 3])) return false;
            found = true;
        }
        return found;

        static bool Writable(string options)
        {
            var parts = options.Split(',');
            return parts.Contains("rw") && !parts.Contains("ro");
        }
    }
}
