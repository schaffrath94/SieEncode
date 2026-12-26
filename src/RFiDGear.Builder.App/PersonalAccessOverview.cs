using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

// Display only. Opening a project, using the catalog or starting a station must still
// verify the current policy and the concrete device, customer and file independently.
internal sealed record LocalGroupMembership(Guid LibraryId, long Revision, string PersonalName,
    string Fingerprint, string Person, string Device, string[] Groups, string CustomerScope, string DisplayRights)
{
    public string Title => $"{Person} · {Device}";
    public string GroupList => string.Join(", ", Groups);
    public string Source => $"Bibliothek {LibraryId:D} · Revision {Revision}";
    public string Identity => $"{PersonalName} · {Fingerprint}";
}

internal sealed record DeviceAssignment(LocalGroupMembership? Membership, string Description, bool Inactive = false, bool Unassigned = false);

internal sealed record PersonalAccessOverview(int Identities, int ValidIdentities, int Registrations,
    int Unverified, bool Inactive, bool Unassigned, LocalGroupMembership[] Matches)
{
    internal static bool IsCurrent(WindowsVaultIdentity identity, DateTimeOffset now) =>
        identity.Certificate.HasPrivateKey &&
        now.UtcDateTime >= identity.Certificate.NotBefore.ToUniversalTime() &&
        now.UtcDateTime < identity.Certificate.NotAfter.ToUniversalTime();

    internal static PersonalAccessOverview Read(string directory, Func<IReadOnlyList<WindowsVaultIdentity>> list,
        DateTimeOffset now)
    {
        var identities = list();
        try
        {
            var valid = identities.Where(i => IsCurrent(i, now)).ToArray();
            string[] files;
            try { files = Directory.GetFiles(directory, "*.trust.bin", SearchOption.TopDirectoryOnly); }
            catch (DirectoryNotFoundException) { files = []; }
            var matches = new List<LocalGroupMembership>();
            var unverified = 0;
            var inactive = false;
            var unassigned = false;
            foreach (var file in files.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (!Guid.TryParseExact(Path.GetFileName(file)[..^".trust.bin".Length], "N", out var id))
                {
                    unverified++;
                    continue;
                }
                VerifiedGroupPolicy verified;
                try
                {
                    verified = new OfflineGroupTrustStore(file, id, new WindowsGroupTrustProtection(id)).LoadOffline();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException
                    or ArgumentException or InvalidOperationException or InvalidDataException or FormatException or JsonException)
                {
                    unverified++;
                    continue;
                }
                var policy = verified.Policy;
                if (policy.Version != 2) { unverified++; continue; }

                foreach (var identity in valid)
                {
                    var assignment = Inspect(verified, identity, now);
                    if (assignment.Membership is { } member) matches.Add(member);
                    inactive |= assignment.Inactive;
                    unassigned |= assignment.Unassigned;
                }
            }
            return new(identities.Count, valid.Length, files.Length, unverified, inactive, unassigned, matches.ToArray());
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
    }

    // Same device and membership checks for the current overview and for both verified snapshots in an import.
    internal static DeviceAssignment Inspect(VerifiedGroupPolicy verified, WindowsVaultIdentity identity, DateTimeOffset now)
    {
        if (!IsCurrent(identity, now)) return new(null, "Persönlicher Zugang nicht gültig.");
        var policy = verified.Policy;
        if (policy.Version != 2) return new(null, "Dieser Stand enthält keine persönlichen Geräte.");
        var certificate = identity.Certificate;
        var fingerprint = CertificateVaultService.Fingerprint(certificate);
        var encoded = Convert.ToBase64String(certificate.RawData);
        var person = policy.People.SingleOrDefault(p => p.Devices.Any(d =>
            d.Fingerprint == fingerprint && d.Certificate == encoded));
        if (person is null) return new(null, "Kein passendes Gerät.");
        var device = person.Devices.Single(d => d.Fingerprint == fingerprint && d.Certificate == encoded);
        var label = $"{person.Name} · {device.Name}";
        if (!person.Enabled) return new(null, label + " · Person deaktiviert.", Inactive: true);
        if (!device.Enabled) return new(null, label + " · Gerät deaktiviert.", Inactive: true);

        var names = new List<string>();
        var ids = new List<string>();
        var duplicates = policy.Groups.GroupBy(g => g.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(same => same.Count() > 1).Select(same => same.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        KeyLibraryDisclosureAccess? access = null;
        foreach (var group in policy.Groups.Where(g => g.Members.Contains(person.Id, StringComparer.Ordinal)))
        {
            try
            {
                var member = KeyLibraryDisclosure.RequireMember(verified, group.Id, certificate, now);
                if (member.PersonId != person.Id) continue;
                access = member;
            }
            catch (CryptographicException) { continue; }
            names.Add(duplicates.Contains(group.Name.Trim()) ? $"{group.Name} ({group.Id})" : group.Name);
            ids.Add($"{group.Name} ({group.Id})");
        }
        if (access is null) return new(null, label + " · Keiner aktiven Gruppe zugeordnet.", Unassigned: true);
        var scope = !policy.CustomerScopesEnabled ? "Gemeinsamer Bestand ohne Kundentrennung" :
            person.AllKeyLibraryCustomers ? "Alle Kunden einschließlich neuer Kunden" :
            person.KeyLibraryCustomers.Length == 0 ? "Keine Kundenfreigabe für die Bibliothek" :
            $"Ausgewählte Kunden · {person.KeyLibraryCustomers.Length}";
        var displayRights = access.CanCopy ? "Klartextanzeige und Kopieren freigegeben" :
            access.CanView ? "Klartextanzeige freigegeben, Kopieren gesperrt" : "Klartextanzeige und Kopieren gesperrt";
        var membership = new LocalGroupMembership(policy.LibraryId, policy.Revision, identity.DisplayName, fingerprint,
            person.Name, device.Name, names.Order(StringComparer.CurrentCultureIgnoreCase).ToArray(), scope, displayRights);
        var customers = policy.CustomerScopesEnabled && !person.AllKeyLibraryCustomers && person.KeyLibraryCustomers.Length > 0
            ? " (" + string.Join(", ", person.KeyLibraryCustomers.Order()) + ")" : "";
        return new(membership, $"{label} · Person {person.Id}\nGruppen: {string.Join(", ", ids.Order())}\n{scope}{customers}\n{displayRights}");
    }
}
