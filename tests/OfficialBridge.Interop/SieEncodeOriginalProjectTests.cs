using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Services.SecureKeys;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    // Deserialize the entire build using the original database reader. Never execute
    // the imported tasks, configure a device or register a key provider in this test.
    [Theory]
    [InlineData("DF_KEY_AES", false)]
    [InlineData("DF_KEY_AES", true)]
    [InlineData("DF_KEY_DES", false)]
    [InlineData("DF_KEY_DES", true)]
    [InlineData("DF_KEY_3K3DES", false)]
    [InlineData("DF_KEY_3K3DES", true)]
    public Task GeneratedProjectsLoadWithNativeSlots(string algorithm, bool extension) =>
        StaTestRunner.RunOnStaThreadAsync(async () =>
        {
            using var fixture = new OfficialProjectFixture(Shells(), algorithm, extension);
            var expected = fixture.Build.Bindings.ToDictionary(b => b.Reference);
            var projects = Directory.GetFiles(fixture.Build.ProjectDirectory, "*.rfPrj");
            Assert.Equal(extension ? 6 : 7, projects.Length);
            foreach (var path in projects)
            {
                var document = RfPrjArchive.Load(path);
                OfficialTaskBindings.Validate(document);
                var loaded = await LoadTasksAsync(document);
                var tasks = document.Summarize();
                Assert.Equal(tasks.Count, loaded.Length);
                for (int i = 0; i < tasks.Count; ++i)
                {
                    var item = loaded[i];
                    var type = item.SelectedTaskType.ToString();
                    Assert.Equal(tasks[i].Type, type);
                    Assert.Equal(TaskXml.Get(document.Tasks[i], "CurrentTaskIndex"), item.CurrentTaskIndex);
                    string[] slots = type switch
                    {
                        "AppExistCheck" => [SecureKeySlots.DesfireAppCurrent],
                        "CreateApplication" or "DeleteApplication" or "FormatDesfireCard" or "PICCMasterKeySettingsChangeover"
                            => [SecureKeySlots.DesfirePiccCurrent],
                        "PICCMasterKeyChangeover" => [SecureKeySlots.DesfirePiccCurrent, SecureKeySlots.DesfirePiccNew],
                        "CreateFile" or "ChangeFileSettings" or "ReadAppSettings" or "CheckAppKeyCount" or
                            "CheckFileSettings" or "ApplicationKeySettingsChangeover" => [SecureKeySlots.DesfireAppCurrent],
                        "ReadData" => [SecureKeySlots.DesfireRead],
                        "WriteData" => [SecureKeySlots.DesfireWrite],
                        "ApplicationKeyChangeover" when !extension && item.SelectedDesfireAppKeyNumberCurrent != "0"
                            => [SecureKeySlots.DesfireAppCurrent, SecureKeySlots.DesfireAppOld, SecureKeySlots.DesfireAppNew],
                        "ApplicationKeyChangeover" => [SecureKeySlots.DesfireAppCurrent, SecureKeySlots.DesfireAppNew],
                        _ => throw new InvalidDataException("Unexpected original task")
                    };
                    Assert.Equal(slots, item.KeyBindings.Select(b => b.Slot).ToArray());
                    foreach (var binding in item.KeyBindings)
                    {
                        Assert.Equal(BridgeKeyProvider.ProviderId, binding.ProviderId);
                        Assert.True(SecureKeySyntax.IsValidReferenceFor(binding.ProviderId, binding.Reference));
                        Assert.True(item.IsKeyBound(binding.Slot));
                        var original = expected[binding.Reference];
                        Assert.Equal(type, original.TaskType);
                        Assert.Equal(original.Slot, binding.Slot);
                        Assert.Equal(original.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), item.CurrentTaskIndex);
                        Assert.True(expected.Remove(binding.Reference));
                    }
                    if (type == "ReadAppSettings") Assert.Equal("Exact", item.AppSettingsCompareMode.ToString());
                    if (type == "CheckFileSettings")
                    {
                        Assert.Equal("AllSelected", item.FileSettingsCompareMode.ToString());
                        Assert.Equal("Equal", item.FileSizeRelation.ToString());
                        Assert.Equal(extension ? 0xF10203 : 0x010203, item.AppNumberCurrentAsInt);
                    }
                }
            }
            Assert.Empty(expected);
        });
}
