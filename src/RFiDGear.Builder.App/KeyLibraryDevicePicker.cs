using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>One signed person/device per session. Never choose by strongest permission.</summary>
internal sealed class KeyLibraryDevicePicker : ComboBox
{
    private sealed record Device(string Label, KeyLibraryDisclosureAccess Access);
    private bool loading;
    internal event Action? DeviceChanged;
    internal KeyLibraryDisclosureAccess? Access => (SelectedItem as Device)?.Access;
    internal GroupPolicyCheckpoint? Checkpoint { get; private set; }
    internal string? SelectedLabel => (SelectedItem as Device)?.Label;

    internal KeyLibraryDevicePicker()
    {
        Name = "LibraryDevice";
        DisplayMemberPath = nameof(Device.Label);
        SetResourceReference(StyleProperty, typeof(ComboBox));
        Width = 310;
        Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(this, "Persönlichen Zugang wählen");
        SelectionChanged += (_, _) =>
        {
            if (!loading) DeviceChanged?.Invoke();
        };
    }

    internal DockPanel GroupBar(ComboBox groups)
    {
        var bar = new DockPanel();
        DockPanel.SetDock(this, Dock.Right);
        bar.Children.Add(this);
        bar.Children.Add(new TextBlock { Text = "Gruppe", VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(3, 0, 9, 0) });
        AutomationProperties.SetName(groups, "Bibliothek und Gruppe");
        bar.Children.Add(groups);
        return bar;
    }

    internal void ClearDevices()
    {
        loading = true;
        try { Checkpoint = null; ItemsSource = null; Visibility = Visibility.Collapsed; }
        finally { loading = false; }
    }

    internal void Bind(VerifiedGroupPolicy policy, string group, IEnumerable<X509Certificate2> identities,
        bool requireFull, string? preferredFingerprint)
    {
        var devices = new List<Device>();
        foreach (var identity in identities)
        {
            KeyLibraryDisclosureAccess access;
            try { access = KeyLibraryDisclosure.RequireMember(policy, group, identity, DateTimeOffset.UtcNow); }
            catch (CryptographicException) { continue; }
            var person = policy.Policy.People.Single(p => p.Id == access.PersonId);
            if (requireFull && policy.Policy.CustomerScopesEnabled && !person.AllKeyLibraryCustomers) continue;
            var device = person.Devices.Single(d => d.Fingerprint == access.DeviceFingerprint);
            devices.Add(new($"{person.Name} · {device.Name} · {access.DeviceFingerprint[..10]}", access));
        }
        loading = true;
        try
        {
            Checkpoint = policy.Checkpoint;
            ItemsSource = devices;
            SelectedItem = preferredFingerprint is null && devices.Count == 1
                ? devices[0] : devices.SingleOrDefault(d => d.Access.DeviceFingerprint == preferredFingerprint);
            Visibility = devices.Count > 1 || devices.Count == 1 && Access is null
                ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { loading = false; }
    }

    internal X509Certificate2 RequireSelected(IEnumerable<X509Certificate2> identities)
    {
        var fingerprint = Access?.DeviceFingerprint ??
            throw new CryptographicException("Bitte den persönlichen Zugang wählen.");
        return identities.SingleOrDefault(c => CertificateVaultService.Fingerprint(c) == fingerprint)
            ?? throw new CryptographicException("Das gewählte persönliche Gerät ist nicht mehr verfügbar.");
    }

    internal static string Permissions(KeyLibraryDisclosureAccess access) =>
        access.CanCopy ? "Anzeigen und Kopieren erlaubt" :
        access.CanView ? "Anzeigen erlaubt, Kopieren gesperrt" : "Schlüsselwerte verborgen · Anzeigen und Kopieren gesperrt";
}
