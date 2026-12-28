using System.Collections.Frozen;
using System.Xml.Linq;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

/// <summary>One expected check. The opaque reference identifies a slot, never a permission.</summary>
public sealed record OfficialBridgeCheck(
    int TaskIndex, string TaskType, string ApplicationId, int? FileNumber, string Algorithm, string Reference)
{
    // One immutable copy of the expected wire values, independent of subsequent profile or XML edits.
    public IReadOnlyDictionary<string, int>? ExpectedFileSettings { get; internal init; }
}

/// <summary>
/// Offline preparation for the separate official host. Only generates independent checks
/// of a single card-level credential or known applications and files. Does not
/// export, register a provider, or execute a run.
/// </summary>
public sealed record OfficialBridgeCheckPlan(RfPrjDocument Project, IReadOnlyList<OfficialBridgeCheck> Checks)
{
    public const string Provider = "bridge-client";
    public const string Slot = "desfire.app.current";
    public const int KeyNumber = 0;

    public const string ExpectedUidVariable = "$EXPECTEDUID";
    public const int UidTaskIndex = 1;
    public bool RequiresUid => Generated?.RequiresUid == true;
    public int TaskCount => Checks.Count + (RequiresUid ? 1 : 0);

    private sealed record Projection(XDocument Xml, IReadOnlyList<OfficialBridgeCheck> Checks, bool RequiresUid = false);
    private Projection? Generated { get; init; }

    private static OfficialBridgeCheckPlan Capture(RfPrjDocument document, List<OfficialBridgeCheck> checks)
    {
        var frozen = checks.AsReadOnly();
        return new(document, frozen) { Generated = new(new XDocument(document.Xml), frozen) };
    }

    /// <summary>
    /// Bind every metadata check directly to the host's first CheckUID task.
    /// The caller must pass the approved UID with this run, never in the archive.
    /// </summary>
    public OfficialBridgeCheckPlan ForApprovedCard()
    {
        if (Generated is null || RequiresUid || !MatchesGeneratedProject(Project))
            throw new InvalidDataException("Für die Kartenfreigabe wird ein unveränderter Prüfplan benötigt.");

        var guarded = StartWithUidCheck(Project.ManifestVersion);
        // Use the private captured projection, never copy a caller-edited task.
        foreach (var task in Generated.Xml.Root!.Element("TaskCollection")!.Elements("anyType"))
            TaskXml.SetCondition(guarded.Append(task), UidTaskIndex, "NoError");

        return new(guarded, Checks) { Generated = new(new XDocument(guarded.Xml), Checks, RequiresUid: true) };
    }

    internal static RfPrjDocument StartWithUidCheck(string manifestVersion)
    {
        var guarded = RfPrjDocument.Create(manifestVersion);
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
        var first = guarded.Append(new XElement("anyType",
            new XAttribute(xsi + "type", "GenericChipTaskViewModel")));
        TaskXml.Set(first, "SelectedTaskType", "CheckUID");
        TaskXml.Set(first, "SelectedUIDOfChip", ExpectedUidVariable);
        TaskXml.SetMetadata(first, UidTaskIndex, "CheckUID");
        return guarded;
    }

    /// <summary>Check the exact generated tasks after a round trip, ignoring only XML indentation.</summary>
    public bool MatchesGeneratedProject(RfPrjDocument candidate)
    {
        if (Generated is null || !ReferenceEquals(Generated.Checks, Checks) ||
            !XNode.DeepEquals(Generated.Xml, Project.Xml)) return false;
        if (ReferenceEquals(Project, candidate)) return true;
        var copy = new XDocument(candidate.Xml);
        copy.DescendantNodes().OfType<XText>().Where(t => (t.Parent is null or { HasElements: true }) &&
            t.NodeType == System.Xml.XmlNodeType.Text && string.IsNullOrWhiteSpace(t.Value)).Remove();
        return XNode.DeepEquals(Generated.Xml, copy);
    }

    /// <summary>One card-level check, never a sequence of automatic credential attempts.</summary>
    public static OfficialBridgeCheckPlan CreateCardAuthentication(string algorithm)
    {
        if (!ProfileValidator.IsSupportedKeyType(algorithm))
            throw new InvalidDataException("Schlüsseltyp für die Kartenprüfung wird nicht unterstützt.");
        var document = RfPrjDocument.Create();
        var checks = new List<OfficialBridgeCheck>();
        AddCheck(document, checks, "AuthenticateApplication", "000000", algorithm);
        return Capture(document, checks);
    }

    /// <summary>
    /// Project the selected, version-bound profiles to a read-only metadata plan.
    /// No vault is opened. A complete set of references does not prove access to any key.
    /// </summary>
    public static OfficialBridgeCheckPlan CreateForBoundProject(ProfileLibrary profiles, ProjectDefinition project)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(project);
        ProfileBindingService.EnsureBuildCompatible(project, profiles);
        ProjectKeyLibraryResolution.EnsureSafeStoredProject(project);
        if (project.Project.KeyLibrary is { } binding)
        {
            var required = ProjectKeyLibraryResolution.RequiredSlots(project, profiles);
            if (binding.Bindings.Length != required.Count || binding.Bindings.Any(b => !required.ContainsKey(b.Slot)))
                throw new InvalidDataException("Schlüsselzuordnungen passen nicht zum gewählten Projektumfang.");
        }

        var composition = profiles.Compose(project.Profiles.Base, project.Profiles.Customers);
        var plan = Create(composition, project).ForApprovedCard();
        if (!plan.MatchesGeneratedProject(plan.Project) || RfPrjSecretProtection.FindPlaintextSecretElements(plan.Project).Count != 0)
            throw new InvalidDataException("Kein schlüsselfreier Prüfplan verfügbar.");
        return plan;
    }

    public static OfficialBridgeCheckPlan Create(ComposedProfiles profiles, ProjectDefinition project)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(project);
        if (project.Project.CardMode is not (CardOperationMode.FullCard or CardOperationMode.ExtendExisting))
            throw new InvalidDataException("Unbekannter Kartenmodus für die externe Prüfung.");
        var selected = CardOperationMode.SelectApplications(profiles, project);
        if (selected.Count == 0 || ProfileValidator.ValidateApplications(selected, profiles.Variables).Count != 0)
            throw new InvalidDataException("Für die externe Prüfung einen gültigen, eindeutigen Applikationsstand auswählen.");

        var document = RfPrjDocument.Create();
        var checks = new List<OfficialBridgeCheck>();
        foreach (var application in selected)
        {
            var aid = ProfileValidator.NormalizeAid(application.Id);
            if (aid.Length != 6 || aid == "000000")
                throw new InvalidDataException("Die Kartenebene ist kein Ziel der Applikationsprüfung.");

            XElement Add(string type, FileDefinition? file = null) =>
                AddCheck(document, checks, type, aid, application.KeyType, file);

            var settings = Add("ReadAppSettings");
            TaskXml.SetKeySettings(settings, application.ProductiveKeySettings, application.ChangeKeyMode);
            TaskXml.Set(settings, "AppSettingsCompareMode", "Exact");
            TaskXml.Set(Add("CheckAppKeyCount"), "SelectedDesfireAppMaxNumberOfKeys", application.KeyCount);
            foreach (var file in application.Files)
            {
                var task = Add("CheckFileSettings", file);
                SetExactFileComparison(task, file);
            }
        }
        return Capture(document, checks);
    }


    internal static void SetExactFileComparison(XElement task, FileDefinition file)
    {
        TaskXml.SetFile(task, file);
        TaskXml.Set(task, "FileSettingsCompareMode", "AllSelected");
        TaskXml.Set(task, "FileSizeRelation", "Equal");
        foreach (var field in new[] { "Type", "Size", "CommunicationMode", "ReadRight", "WriteRight", "ReadWriteRight", "ChangeRight" })
            TaskXml.Set(task, "IsFile" + field + "Compared", "true");
    }

    // Build from structured metadata only. Copying an old shell or a complete
    // project could include embedded keys, labels, output paths or payloads.
    private static XElement AddCheck(RfPrjDocument document, List<OfficialBridgeCheck> checks,
        string type, string aid, string algorithm, FileDefinition? file = null)
    {
        var index = checked((checks.Count + 1) * 10);
        var reference = "check/" + Guid.NewGuid().ToString("N");
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
        var task = document.Append(new XElement("anyType",
            new XAttribute(xsi + "type", "MifareDesfireSetupViewModel")));
        TaskXml.Set(task, "SelectedTaskType", type);
        TaskXml.SetMetadata(task, index, type);
        TaskXml.Set(task, "AppNumberCurrent", "0x" + aid);
        TaskXml.Set(task, "SelectedDesfireAppKeyEncryptionTypeCurrent", algorithm);
        TaskXml.Set(task, "SelectedDesfireAppKeyNumberCurrent", KeyNumber);
        task.Add(new XElement("KeyBindings", new XElement("KeyBindingEntry",
            new XElement("Slot", Slot), new XElement("ProviderId", Provider),
            new XElement("Reference", reference))));
        checks.Add(new(index, type, aid, file?.Id, algorithm, reference)
        {
            ExpectedFileSettings = file is null ? null : new Dictionary<string, int>
            {
                ["fileType"] = file.Type switch
                {
                    "StdDataFile" => 0, "BackupFile" => 1, _ => throw new InvalidDataException()
                },
                ["fileSize"] = file.Size,
                ["communicationMode"] = file.Communication switch
                {
                    "CM_PLAIN" => 0, "CM_MAC" => 1, "CM_ENCRYPT" => 3, _ => throw new InvalidDataException()
                },
                ["accessRead"] = file.Access.Read,
                ["accessWrite"] = file.Access.Write,
                ["accessReadWrite"] = file.Access.ReadWrite,
                ["accessChange"] = file.Access.Change
            }.ToFrozenDictionary(StringComparer.Ordinal)
        });
        return task;
    }
}
