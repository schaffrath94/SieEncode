using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

// Display only. Opening a project, using the catalog or starting a station must still
// verify the current policy and the concrete device, customer and file independently.
internal sealed record LocalGroupMembership(Guid LibraryId, long Revision, string PersonalName,
    string Fingerprint, string Person, string Device, string[] Groups, string CustomerScope)
{
    public string Title => $"{Person} · {Device}";
    public string GroupList => string.Join(", ", Groups);
    public string Source => $"Bibliothek {LibraryId:D} · Revision {Revision}";
    public string Identity => $"{PersonalName} · {Fingerprint}";
}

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

                var duplicates = policy.Groups.GroupBy(g => g.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Where(same => same.Count() > 1).Select(same => same.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var identity in valid)
                {
                    var certificate = identity.Certificate;
                    var fingerprint = CertificateVaultService.Fingerprint(certificate);
                    var encoded = Convert.ToBase64String(certificate.RawData);
                    var person = policy.People.SingleOrDefault(p => p.Devices.Any(d =>
                        d.Fingerprint == fingerprint && d.Certificate == encoded));
                    if (person is null) continue;
                    var device = person.Devices.Single(d => d.Fingerprint == fingerprint && d.Certificate == encoded);
                    if (!person.Enabled || !device.Enabled) { inactive = true; continue; }

                    var names = new List<string>();
                    foreach (var group in policy.Groups.Where(g => g.Members.Contains(person.Id, StringComparer.Ordinal)))
                    {
                        try
                        {
                            var access = KeyLibraryDisclosure.RequireMember(verified, group.Id, certificate, now);
                            if (access.PersonId != person.Id) continue;
                        }
                        catch (CryptographicException) { continue; }
                        names.Add(duplicates.Contains(group.Name.Trim()) ? $"{group.Name} ({group.Id})" : group.Name);
                    }
                    if (names.Count == 0) { unassigned = true; continue; }
                    var scope = !policy.CustomerScopesEnabled ? "Gemeinsamer Bestand ohne Kundentrennung" :
                        person.AllKeyLibraryCustomers ? "Alle Kunden einschließlich neuer Kunden" :
                        person.KeyLibraryCustomers.Length == 0 ? "Keine Kundenfreigabe für die Bibliothek" :
                        $"Ausgewählte Kunden · {person.KeyLibraryCustomers.Length}";
                    matches.Add(new(id, policy.Revision, identity.DisplayName, fingerprint, person.Name, device.Name,
                        names.Order(StringComparer.CurrentCultureIgnoreCase).ToArray(), scope));
                }
            }
            return new(identities.Count, valid.Length, files.Length, unverified, inactive, unassigned, matches.ToArray());
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
    }
}
