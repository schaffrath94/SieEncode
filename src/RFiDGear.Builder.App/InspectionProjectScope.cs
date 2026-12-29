using System.IO;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.App;

// Copy only validated display fields. No key references, file contents, project,
// XML task, or resolved credentials remain attached to the visual tree.
internal sealed record InspectionProjectScope(bool Extension, int TaskCount, InspectionProjectScope.Application[] Applications)
{
    internal sealed record Application(string Aid, string Algorithm, int KeyCount, string Settings, PlannedFile[] Files);
    internal sealed record PlannedFile(int Number, string Type, int Size, string Communication,
        int Read, int Write, int ReadWrite, int Change);

    internal static InspectionProjectScope FromPlan(OfficialBridgeCheckPlan plan, ProfileLibrary profiles, ProjectDefinition project)
    {
        var composition = profiles.Compose(project.Profiles.Base, project.Profiles.Customers);
        var selected = CardOperationMode.SelectApplications(composition, project)
            .ToDictionary(app => ProfileValidator.NormalizeAid(app.Id), StringComparer.Ordinal);
        var applications = plan.Checks.GroupBy(check => check.ApplicationId).Select(group =>
        {
            var app = selected[group.Key];
            var settings = group.Single(check => check.TaskType == "ReadAppSettings");
            var files = group.Where(check => check.FileNumber is not null).Select(DescribeFile).ToArray();
            return new Application(group.Key, settings.Algorithm.Replace("DF_KEY_", "", StringComparison.Ordinal),
                app.KeyCount, app.ProductiveKeySettings.ToUpperInvariant(), files);
        }).ToArray();
        return new(CardOperationMode.IsExtension(project), plan.TaskCount, applications);
    }

    private static PlannedFile DescribeFile(OfficialBridgeCheck check)
    {
        var values = check.ExpectedFileSettings ?? throw new InvalidDataException();
        var type = values["fileType"] switch
        {
            0 => "Standard", 1 => "Backup", _ => throw new InvalidDataException()
        };
        var mode = values["communicationMode"] switch
        {
            0 => "Klartext", 1 => "MAC", 3 => "Verschlüsselt", _ => throw new InvalidDataException()
        };
        return new(check.FileNumber!.Value, type, values["fileSize"], mode,
            values["accessRead"], values["accessWrite"], values["accessReadWrite"], values["accessChange"]);
    }
}
