using System.Collections.Frozen;
using System.Globalization;
using System.Xml.Linq;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

public sealed record OfficialTaskBinding(int TaskIndex, string TaskType, string Slot, string Algorithm, string Reference,
    string Artifact, uint ApplicationId, int KeyNumber, string Usage)
{
    // File and directory targets are project metadata. The provider callback
    // reports the authentication context, not these targets.
    public int? FileNumber { get; init; }
    public uint? TargetApplicationId { get; init; }

    // One necessary comparison only. A matching request does not authenticate
    // the host, establish the loaded revision, approve a card or open a vault.
    public bool MatchesRequest(string artifact, string? taskIndex, string? slot, string? reference,
        string? algorithm, string? usage, long? applicationId, int? number, bool interactive)
    {
        var wireAlgorithm = Algorithm switch
        {
            "DF_KEY_AES" => "aes128",
            "DF_KEY_DES" => "des",
            "DF_KEY_3K3DES" => "tripleDes3K",
            _ => null
        };
        return !interactive && wireAlgorithm is not null && wireAlgorithm == algorithm &&
               Artifact == artifact && TaskIndex.ToString(CultureInfo.InvariantCulture) == taskIndex &&
               Slot == slot && Reference == reference && Usage == usage &&
               ApplicationId == applicationId && KeyNumber == number;
    }
}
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
            "AppExistCheck" when TaskXml.Get(task, "AppNumberCurrent") == "0" &&
                TaskXml.Get(task, "SelectedDesfireAppKeyNumberCurrent") == "0" &&
                TaskXml.Get(task, "SelectedDesfireAppKeyEncryptionTypeCurrent") ==
                TaskXml.Get(task, "SelectedDesfireMasterKeyEncryptionTypeCurrent") => [App],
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

    private static string SingleValue(XElement task, string field)
    {
        if (task.Elements(field).Count() != 1) throw Invalid();
        return TaskXml.Get(task, field);
    }

    private static int Number(XElement task, string field, int maximum = 13)
    {
        var value = SingleValue(task, field);
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number < 0 || number > maximum || number.ToString(CultureInfo.InvariantCulture) != value) throw Invalid();
        return number;
    }

    private static OfficialTaskBinding Binding(XElement task, string field, int index, string artifact, string reference)
    {
        var type = SingleValue(task, "SelectedTaskType");
        var aidText = SingleValue(task, "AppNumberCurrent");
        // AppExistCheck is special: its application slot authenticates to
        // directory 0 with PICC key 0. AppNumberNew is only a comparison target.
        var directory = type == "AppExistCheck";
        var cardLevel = directory || field is Picc or "DesfireMasterKeyTarget";
        uint aid = 0;
        uint? targetAid = null;
        if (cardLevel)
        {
            if (aidText != "0") throw Invalid();
            if (directory || type is "CreateApplication" or "DeleteApplication")
            {
                var target = SingleValue(task, "AppNumberNew");
                if (!ValidApplication(target, out var selected)) throw Invalid();
                targetAid = selected;
            }
        }
        else if (!ValidApplication(aidText, out aid)) throw Invalid();

        var number = field switch
        {
            "DesfireReadKeyCurrent" => Number(task, "SelectedDesfireReadKeyNumber"),
            "DesfireWriteKeyCurrent" => Number(task, "SelectedDesfireWriteKeyNumber"),
            App when type == "ApplicationKeyChangeover" &&
                SingleValue(task, "SelectedDesfireAppKeySettingsCreateNewApp") == "ChangeKeyUsingMK" => 0,
            App or Old or Target => Number(task, "SelectedDesfireAppKeyNumberCurrent"),
            _ => 0
        };
        if ((cardLevel || type is "CreateFile" or "ApplicationKeySettingsChangeover") && number != 0) throw Invalid();
        var usage = field switch
        {
            Old => "changeKeyCurrent",
            "DesfireMasterKeyTarget" or Target => "changeKeyNew",
            _ => "authenticate"
        };
        return new(index, type, Slots[field], Algorithm(task, field), reference, artifact, aid, number, usage)
        {
            TargetApplicationId = targetAid,
            FileNumber = type is "WriteData" or "ReadData" or "CreateFile" or "ChangeFileSettings" or "CheckFileSettings"
                ? Number(task, "FileNumberCurrent", 31) : null
        };
    }

    private static bool ValidApplication(string value, out uint aid)
    {
        aid = 0;
        return value.Length == 8 && value.StartsWith("0x", StringComparison.Ordinal) &&
            uint.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out aid) && aid != 0;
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

    public static OfficialBoundProject BindGenerated(RfPrjDocument source, string artifact)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(artifact) || Path.GetFileName(artifact) != artifact ||
            artifact.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !artifact.EndsWith(".rfPrj", StringComparison.Ordinal)) throw Invalid();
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
                if (TaskXml.Get(task, "SelectedTaskType") == "AppExistCheck" &&
                    !string.Equals(value, TaskXml.Get(task, Picc), StringComparison.OrdinalIgnoreCase)) throw Invalid();
                if (!ProjectContractValidator.IsValidKey(value, Algorithm(task, field)) || !value.All(Uri.IsHexDigit)) throw Invalid();
                var reference = "job/" + Guid.NewGuid().ToString("N");
                if (!int.TryParse(TaskXml.Get(task, "CurrentTaskIndex"), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                    throw Invalid();
                metadata.Add(Binding(task, field, index, artifact, reference));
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

    public static void ValidateBound(RfPrjDocument document, string artifact, IReadOnlyList<OfficialTaskBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentException.ThrowIfNullOrWhiteSpace(artifact);
        var selected = bindings.Where(b => b.Artifact == artifact).ToArray();
        if (selected.Length == 0) throw Invalid();
        Validate(document, new HashSet<string>(StringComparer.Ordinal), artifact, selected);
    }

    internal static void Validate(RfPrjDocument document, HashSet<string> seen,
        string artifact = "", IReadOnlyList<OfficialTaskBinding>? selected = null)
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
                var reference = TaskXml.Get(entries[i], "Reference");
                var binding = Binding(task, required[i], index, artifact, reference);
                var position = seen.Count - priorCount;
                if (selected is not null && (position >= selected.Count || binding != selected[position])) throw Invalid();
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
        if (selected is not null && selected.Count != seen.Count - priorCount) throw Invalid();
        if (document.Xml.Descendants().Count(e => e.Name.LocalName == "KeyBindingEntry") != seen.Count - priorCount ||
            document.Xml.Descendants().Count(e => e.Name.LocalName == "KeyBindings") != document.Tasks.Count(t => t.Element("KeyBindings") != null))
            throw Invalid();
    }

    private static InvalidDataException Invalid() =>
        new("RFiDGear-Aufgabe oder Schlüsselzuordnung ist unvollständig, doppelt oder für das Original nicht bestätigt.");
}
