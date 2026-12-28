using System;
using System.Collections.Generic;
using System.Linq;

// Fixed fixture contract shared only by the two test assemblies. One original task
// per CheckUID gate. The observer never accepts an external job or a task list.
internal sealed class SyntheticCodingFlow(string scenario)
{
    internal static readonly string[] Cases =
    [
        "flow-prepared", "flow-new", "flow-extend", "flow-collision", "flow-swapped", "flow-denied",
        "flow-uncertain", "flow-immediate", "flow-revoked", "flow-held", "flow-other", "flow-independent", "flow-metadata",
        "flow-revision", "flow-project-edit", "flow-partial-key", "flow-occupied", "flow-second"
    ];

    internal bool Extension => scenario is "flow-extend" or "flow-collision";
    internal bool Mastering => Extension || scenario == "flow-new";
    internal int Aid => Extension ? 0xF10203 : 0x010203;
    internal string Output => Extension ? "bravo.hex" : "alpha.hex";
    internal const string Master = "Synthetic_Mastering.rfPrj";
    internal const string Transport = "Synthetic_CardPreflight_Transport.rfPrj";
    internal const string Coding = "Synthetic_Kodierung.rfPrj";
    internal const string Productive = "Synthetic_CardPreflight_Productive.rfPrj";

    internal IEnumerable<(string File, string[] Types)> Projects()
    {
        if (Mastering)
            yield return (Master, ["AppExistCheck", "CreateApplication", "CreateFile", "WriteData", "ReadData",
                "ChangeFileSettings", "AppExistCheck"]);
        yield return (Transport, ["ReadData"]);
        var coding = new List<string>
        {
            "AppExistCheck", "WriteData", "ReadData", "ApplicationKeyChangeover", "ApplicationKeyChangeover",
            "ApplicationKeyChangeover", "ApplicationKeySettingsChangeover"
        };
        if (!Extension) coding.AddRange(["PICCMasterKeyChangeover", "PICCMasterKeySettingsChangeover"]);
        coding.Add("ReadData");
        yield return (Coding, coding.ToArray());
        yield return (Productive, ["ReadData"]);
    }

    internal IEnumerable<string> Steps() => Projects().SelectMany(p => p.Types);
}
