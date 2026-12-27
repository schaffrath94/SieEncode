using System.Collections.Frozen;
using System.Globalization;
using System.Xml.Linq;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

public sealed record OfficialTaskBinding(int TaskIndex, string TaskType, string Slot, string Algorithm, string Reference);
public sealed record OfficialBoundProject(RfPrjDocument Project, IReadOnlyList<OfficialTaskBinding> Bindings);

/// <summary>
/// Converts factory-generated DESFire tasks to the original host's binding format.
/// This is an offline build step. References are identifiers, never authorization.
/// No external project, provider or command is opened by this class.
/// </summary>
public static class OfficialTaskBindings
{
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    private const string Picc = "DesfireMasterKeyCurrent";
    private const string App = "DesfireAppKeyCurrent";
    private const string Old = "DesfireAppKeyCurrentOld";
    private const string Target = "DesfireAppKeyTarget";
    private static readonly FrozenDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Picc] = "desfire.picc.current", ["DesfireMasterKeyTarget"] = "desfire.picc.new",
        [App] = "desfire.app.current", [Old] = "desfire.app.old", [Target] = "desfire.app.new",
        ["DesfireReadKeyCurrent"] = "desfire.read", ["DesfireWriteKeyCurrent"] = "desfire.write"
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // Mirrors the KeyNeed sets of the reviewed original. Never expose an unused shell
    // default or let an absent binding silently select the reader's embedded key.
    private static string[] Required(XElement task)
    {
        if (task.Attribute(Xsi + "type")?.Value != "MifareDesfireSetupViewModel" ||
            task.Elements("SelectedTaskType").Count() != 1) throw Invalid();
        return TaskXml.Get(task, "SelectedTaskType") switch
        {
            "AppExistCheck" => [],
            "CreateApplication" when TaskXml.Get(task, "AppNumberCurrent") == "0" => [Picc],
            "DeleteApplication" when TaskXml.Get(task, "SelectedDesfireDeleteAuthMethod") is "" or "PiccMasterKey" => [Picc],
            "FormatDesfireCard" or "PICCMasterKeySettingsChangeover" => [Picc],
            "PICCMasterKeyChangeover" => [Picc, "DesfireMasterKeyTarget"],
            "CreateFile" or "ChangeFileSettings" or "ApplicationKeySettingsChangeover" or
                "ReadAppSettings" or "CheckAppKeyCount" or "CheckFileSettings" or "AuthenticateApplication" => [App],
            "ReadData" => ["DesfireReadKeyCurrent"],
            "WriteData" => ["DesfireWriteKeyCurrent"],
            "ApplicationKeyChangeover" => ChangeSlots(task),
            _ => throw Invalid()
        };
    }

    private static string[] ChangeSlots(XElement task)
    {
        var mode = TaskXml.Get(task, "SelectedDesfireAppKeySettingsCreateNewApp");
        if (mode is not ("ChangeKeyUsingMK" or "ChangeKeyUsingKeyNo") ||
            !int.TryParse(TaskXml.Get(task, "SelectedDesfireAppKeyNumberCurrent"), NumberStyles.None,
                CultureInfo.InvariantCulture, out var number) || number is < 0 or > 13) throw Invalid();
        return mode == "ChangeKeyUsingMK" && number != 0 ? [App, Old, Target] : [App, Target];
    }

    private static string Algorithm(XElement task, string field)
    {
        var property = field switch
        {
            Picc => "SelectedDesfireMasterKeyEncryptionTypeCurrent",
            "DesfireMasterKeyTarget" => "SelectedDesfireMasterKeyEncryptionTypeTarget",
            App or Old => "SelectedDesfireAppKeyEncryptionTypeCurrent",
            Target => "SelectedDesfireAppKeyEncryptionTypeTarget",
            "DesfireReadKeyCurrent" => "SelectedDesfireReadKeyEncryptionType",
            "DesfireWriteKeyCurrent" => "SelectedDesfireWriteKeyEncryptionType",
            _ => throw Invalid()
        };
        var algorithm = TaskXml.Get(task, property);
        if (task.Elements(property).Count() != 1 || !ProfileValidator.IsSupportedKeyType(algorithm)) throw Invalid();
        return algorithm;
    }

    public static void EnsureNoLegacyRecognition(string directory, string projectName)
    {
        if (string.IsNullOrWhiteSpace(projectName) || projectName != Path.GetFileName(projectName) ||
            projectName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || projectName is "." or "..") throw Invalid();
        if (File.Exists(Path.Combine(directory, projectName + "_CardRecognition_ReadOnly.rfPrj")))
            throw new InvalidDataException("Im Ausgabeordner liegt eine alte Kartenerkennung. Für das Original einen neuen Ausgabeordner verwenden.");
    }

    public static OfficialBoundProject BindGenerated(RfPrjDocument source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var document = RfPrjDocument.Create(source.ManifestVersion);
        var metadata = new List<OfficialTaskBinding>();
        foreach (var original in source.Tasks)
        {
            if (original.Descendants().Any(e => e.Name.LocalName is "KeyBindings" or "KeyBindingEntry")) throw Invalid();
            var task = document.Append(original);
            var bindings = new XElement("KeyBindings");
            foreach (var field in Required(task))
            {
                var value = TaskXml.Get(task, field);
                if (!ProjectContractValidator.IsValidKey(value, Algorithm(task, field)) || !value.All(Uri.IsHexDigit)) throw Invalid();
                var reference = "job/" + Guid.NewGuid().ToString("N");
                if (!int.TryParse(TaskXml.Get(task, "CurrentTaskIndex"), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                    throw Invalid();
                metadata.Add(new(index, TaskXml.Get(task, "SelectedTaskType"), Slots[field], Algorithm(task, field), reference));
                bindings.Add(new XElement("KeyBindingEntry", new XElement("Slot", Slots[field]),
                    new XElement("ProviderId", OfficialBridgeCheckPlan.Provider), new XElement("Reference", reference)));
            }
            foreach (var field in Slots.Keys)
            {
                if (task.Elements(field).Skip(1).Any()) throw Invalid();
                task.Element(field)?.Remove();
            }
            if (bindings.HasElements) task.Add(bindings);
        }
        Validate(document);
        return new(document, metadata.AsReadOnly());
    }

    /// <summary>Validate the persisted projection independently of the in-memory secret lookup.</summary>
    public static void Validate(RfPrjDocument document) => Validate(document, new HashSet<string>(StringComparer.Ordinal));

    internal static void Validate(RfPrjDocument document, HashSet<string> seen)
    {
        ArgumentNullException.ThrowIfNull(document);
        var priorCount = seen.Count;
        var indexes = new HashSet<int>();
        if (document.ManifestVersion != "2.0.6" || document.Tasks.Count == 0 ||
            document.Xml.Descendants().Any(e => RfPrjSecretProtection.IsSecretElement(e.Name.LocalName)) ||
            document.Xml.DescendantNodes().OfType<XText>().Any(t => t.Value.Contains(
                RfPrjSecretProtection.ReferencePrefix, StringComparison.OrdinalIgnoreCase))) throw Invalid();
        foreach (var task in document.Tasks)
        {
            if (task.Elements("CurrentTaskIndex").Count() != 1 ||
                !int.TryParse(TaskXml.Get(task, "CurrentTaskIndex"), NumberStyles.None, CultureInfo.InvariantCulture, out var index) ||
                index <= 0 || !indexes.Add(index)) throw Invalid();
            var required = Required(task);
            var expected = new XElement("KeyBindings");
            var entries = task.Element("KeyBindings")?.Elements("KeyBindingEntry").ToArray() ?? [];
            if (entries.Length != required.Length || task.Elements("KeyBindings").Count() != (required.Length > 0 ? 1 : 0)) throw Invalid();
            for (int i = 0; i < entries.Length; i++)
            {
                _ = Algorithm(task, required[i]);
                var reference = TaskXml.Get(entries[i], "Reference");
                if (!reference.StartsWith("job/", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(reference.AsSpan(4), "N", out var id) || id == Guid.Empty ||
                    reference != "job/" + id.ToString("N") || !seen.Add(reference)) throw Invalid();
                expected.Add(new XElement("KeyBindingEntry", new XElement("Slot", Slots[required[i]]),
                    new XElement("ProviderId", OfficialBridgeCheckPlan.Provider), new XElement("Reference", reference)));
            }
            if (required.Length == 0) continue;
            var actual = new XElement(task.Element("KeyBindings")!);
            actual.DescendantNodes().OfType<XText>().Where(n => n.Parent!.HasElements && string.IsNullOrWhiteSpace(n.Value)).Remove();
            if (!XNode.DeepEquals(expected, actual)) throw Invalid();
        }
        if (document.Xml.Descendants().Count(e => e.Name.LocalName == "KeyBindingEntry") != seen.Count - priorCount ||
            document.Xml.Descendants().Count(e => e.Name.LocalName == "KeyBindings") != document.Tasks.Count(t => t.Element("KeyBindings") != null))
            throw Invalid();
    }

    private static InvalidDataException Invalid() =>
        new("RFiDGear-Aufgabe oder Schlüsselzuordnung ist unvollständig, doppelt oder für das Original nicht bestätigt.");
}
