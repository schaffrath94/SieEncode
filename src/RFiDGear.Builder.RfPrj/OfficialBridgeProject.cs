using System.Xml.Linq;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

/// <summary>One expected check. The opaque reference identifies a slot, never a permission.</summary>
public sealed record OfficialBridgeCheck(
    int TaskIndex, string TaskType, string ApplicationId, int? FileNumber, string Algorithm, string Reference);

/// <summary>
/// Offline preparation for the optional official host. Only generates independent checks
/// of a single card-level credential or known applications and files. Does not
/// export, register a provider, or execute a run.
/// </summary>
public sealed record OfficialBridgeCheckPlan(RfPrjDocument Project, IReadOnlyList<OfficialBridgeCheck> Checks)
{
    public const string Provider = "bridge-client";
    public const string Slot = "desfire.app.current";
    public const int KeyNumber = 0;

    /// <summary>One card-level check, never a sequence of automatic credential attempts.</summary>
    public static OfficialBridgeCheckPlan CreateCardAuthentication(string algorithm)
    {
        if (!ProfileValidator.IsSupportedKeyType(algorithm))
            throw new InvalidDataException("Schlüsseltyp für die Kartenprüfung wird nicht unterstützt.");
        var document = RfPrjDocument.Create();
        var checks = new List<OfficialBridgeCheck>();
        AddCheck(document, checks, "AuthenticateApplication", "000000", algorithm);
        return new(document, checks.AsReadOnly());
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

            XElement Add(string type, int? fileNumber = null) =>
                AddCheck(document, checks, type, aid, application.KeyType, fileNumber);

            var settings = Add("ReadAppSettings");
            TaskXml.SetKeySettings(settings, application.ProductiveKeySettings, application.ChangeKeyMode);
            TaskXml.Set(settings, "AppSettingsCompareMode", "Exact");
            TaskXml.Set(Add("CheckAppKeyCount"), "SelectedDesfireAppMaxNumberOfKeys", application.KeyCount);
            foreach (var file in application.Files)
            {
                var task = Add("CheckFileSettings", file.Id);
                TaskXml.SetFile(task, file);
                TaskXml.Set(task, "FileSettingsCompareMode", "AllSelected");
                TaskXml.Set(task, "FileSizeRelation", "Equal");
                foreach (var field in new[] { "Type", "Size", "CommunicationMode", "ReadRight", "WriteRight", "ReadWriteRight", "ChangeRight" })
                    TaskXml.Set(task, "IsFile" + field + "Compared", "true");
            }
        }
        return new(document, checks.AsReadOnly());
    }

    // Build from structured metadata only. Copying an old shell or a complete
    // project could include embedded keys, labels, output paths or payloads.
    private static XElement AddCheck(RfPrjDocument document, List<OfficialBridgeCheck> checks,
        string type, string aid, string algorithm, int? fileNumber = null)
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
        checks.Add(new(index, type, aid, fileNumber, algorithm, reference));
        return task;
    }
}
