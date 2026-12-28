using System;
using System.Collections.Generic;
using System.Linq;

internal sealed record SyntheticFile(int Aid, int Id, string Output, string Hex, int Read, int Write, bool Backup = false)
{
    internal int Size => Hex.Length / 2;
}

internal sealed record SyntheticStep(string Type, int Aid, SyntheticFile? File = null, bool Absent = false, bool Final = false);

// Fixed fixture contract shared only by the two test assemblies. One original task
// per CheckUID gate. The observer never accepts an external job or a task list.
internal sealed class SyntheticCodingFlow(string scenario)
{
    internal static readonly string[] Cases =
    [
        "flow-prepared", "flow-new", "flow-extend", "flow-collision", "flow-swapped", "flow-denied",
        "flow-uncertain", "flow-immediate", "flow-revoked", "flow-held", "flow-other", "flow-independent", "flow-metadata",
        "flow-revision", "flow-project-edit", "flow-cancel", "flow-partial-key", "flow-occupied", "flow-second",
        "flow-multi-new", "flow-multi-prepared", "flow-multi-extend",
        "flow-multi-occupied", "flow-multi-crossed", "flow-multi-revoked",
        "flow-backup-lost", "flow-backup-size", "flow-multi-backup-lost", "flow-multi-type"
    ];

    internal bool Extension => scenario is "flow-extend" or "flow-collision" or "flow-multi-extend" or
        "flow-backup-lost" or "flow-backup-size";
    internal bool Multiple => scenario.StartsWith("flow-multi-", StringComparison.Ordinal);
    internal bool Complete => scenario is "flow-new" or "flow-prepared" or "flow-extend" or
        "flow-multi-new" or "flow-multi-prepared" or "flow-multi-extend";
    internal bool Mastering => Extension || scenario is "flow-new" or "flow-multi-new";
    internal int Aid => Extension ? 0xF10203 : 0x010203;
    internal const int Second = 0x040506;
    internal SyntheticFile[] Files
    {
        get
        {
            var first = new SyntheticFile(Aid, 3, Extension ? "bravo.hex" : "alpha.hex", "0123456789ABCDEF", 2, 1, Extension);
            return Multiple ? [first, new(Second, 3, "gamma.hex", "89ABCDEF01234567", 1, 2, !Extension),
                new(Second, 7, "delta.hex", "0123ABCD", 2, 1, Extension)] : [first];
        }
    }
    internal const string Master = "Synthetic_Mastering.rfPrj";
    internal const string Transport = "Synthetic_CardPreflight_Transport.rfPrj";
    internal const string Coding = "Synthetic_Kodierung.rfPrj";
    internal const string Productive = "Synthetic_CardPreflight_Productive.rfPrj";

    internal IEnumerable<(string File, SyntheticStep[] Tasks)> Projects()
    {
        var files = Files;
        var applications = files.GroupBy(f => f.Aid).ToArray();
        if (Mastering)
        {
            var master = new List<SyntheticStep>();
            foreach (var group in applications)
            {
                master.Add(new("AppExistCheck", group.Key, Absent: true));
                master.Add(new("CreateApplication", group.Key));
                foreach (var file in group) master.Add(new("CreateFile", group.Key, file));
                foreach (var file in group)
                {
                    master.Add(new("WriteData", group.Key, file));
                    master.Add(new("ReadData", group.Key, file));
                }
                foreach (var file in group) master.Add(new("ChangeFileSettings", group.Key, file));
                master.Add(new("AppExistCheck", group.Key));
            }
            yield return (Master, master.ToArray());
        }
        yield return (Transport, files.Select(f => new SyntheticStep("ReadData", f.Aid, f)).ToArray());
        var coding = applications.Select(g => new SyntheticStep("AppExistCheck", g.Key)).ToList();
        foreach (var group in applications)
        {
            foreach (var file in group)
            {
                coding.Add(new("WriteData", group.Key, file));
                coding.Add(new("ReadData", group.Key, file));
            }
            for (int i = 0; i < 3; i++) coding.Add(new("ApplicationKeyChangeover", group.Key));
            coding.Add(new("ApplicationKeySettingsChangeover", group.Key));
        }
        if (!Extension)
        {
            coding.Add(new("PICCMasterKeyChangeover", 0));
            coding.Add(new("PICCMasterKeySettingsChangeover", 0));
        }
        coding.AddRange(files.Select(f => new SyntheticStep("ReadData", f.Aid, f, Final: true)));
        yield return (Coding, coding.ToArray());
        yield return (Productive, files.Select(f => new SyntheticStep("ReadData", f.Aid, f)).ToArray());
    }

    internal IEnumerable<SyntheticStep> Steps() => Projects().SelectMany(p => p.Tasks);

    internal IEnumerable<SyntheticStep> Metadata()
    {
        foreach (var group in Files.GroupBy(f => f.Aid))
        {
            yield return new("ReadAppSettings", group.Key);
            yield return new("CheckAppKeyCount", group.Key);
            foreach (var file in group) yield return new("CheckFileSettings", group.Key, file);
        }
    }
}
