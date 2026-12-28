// Test assembly only. Fixed synthetic applications and files, no reader backend.
// The implicit directory probe, explicit tasks and independent reads are counted separately.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using RFiDGear.Infrastructure;
using RFiDGear.Infrastructure.AccessControl;
using RFiDGear.Infrastructure.ReaderProviders;
using RFiDGear.Infrastructure.Tasks;
using RFiDGear.Models;

namespace RFiDGear.Tests;

internal sealed class SyntheticDesfireReader : FakeFileSettingsProvider
{
    private readonly SyntheticCodingFlow flow;
    private readonly string scenario;
    private readonly byte[] original = RandomNumberGenerator.GetBytes(8);
    private sealed class FileState(SyntheticFile target, bool prepared)
    {
        internal readonly SyntheticFile Target = target;
        internal byte[] Data = new byte[target.Size];
        internal bool Hardened = prepared;
        internal int ZeroWrites;
        internal int InitialReads;
        internal int Writes;
        internal int DirectReads;
        internal int FinalReads;
    }

    private readonly HashSet<int> applications = new();
    private readonly Dictionary<(int Aid, int Id), FileState> files = new();
    private readonly Dictionary<(int Aid, int Number), string> slots = new();
    private readonly HashSet<int> activated = new();
    private bool changed;
    private string? transport;
    private string? picc;
    private string? firstPicc;
    private bool implicitProbe;
    private bool remove;
    private byte[]? beforeWrite;
    private (int Aid, int Id)? LostBackup => scenario switch
    {
        "flow-backup-lost" => (flow.Aid, 3),
        "flow-multi-backup-lost" => (SyntheticCodingFlow.Second, 3),
        _ => null
    };
    private bool reapply;
    private bool swapped;
    private int appChanges;
    private int verified;
    private int settingsChanges;
    private int created;
    private int fileCreated;
    private int fileChanged;
    private int initialWrites;
    private int initialReads;
    private int payloadWrites;
    private int directReads;
    private int finalReads;
    private int observations;
    private int probes;
    private int settingsReads;
    private int directoryChecks;
    private int unexpected;
    private readonly int[] order = [1, 2, 0];
    internal int TaskProbes => probes;

    internal SyntheticDesfireReader(string scenario, SyntheticCodingFlow flow)
    {
        this.flow = flow;
        this.scenario = scenario;
        if (flow.Extension)
        {
            applications.Add(0x010203);
            files.Add((0x010203, 3), new FileState(new(0x010203, 3, "base.hex", "0000000000000000", 2, 1), true)
                { Data = original.ToArray() });
        }
        if (!flow.Mastering || scenario == "flow-collision")
            foreach (var target in flow.Files)
            {
                applications.Add(target.Aid);
                files.Add((target.Aid, target.Id), new FileState(target, true));
            }
        if (scenario == "flow-occupied") files[(flow.Aid, 3)].Data[0] = 1;
        if (scenario == "flow-multi-occupied") files[(SyntheticCodingFlow.Second, 3)].Data[0] = 1;
        KeySettings = (byte)(flow.Extension ? 0xEF : 0x0F);
        MaxNumberOfKeys = 3;
    }

    internal void BeginStep(string type)
    {
        Check(!implicitProbe && !remove && !reapply);
        implicitProbe = true;
        if (type == "WriteData" && scenario == "flow-swapped") swapped = true;
    }

    internal void AwaitRemoval() => remove = true;
    private string uid => swapped ? "01020304050608" : "01020304050607";

    private void Check(bool allowed)
    {
        if (allowed) return;
        unexpected++;
        throw new InvalidOperationException("Unexpected operation on the synthetic reader.");
    }

    private static string Fingerprint(string key)
    {
        var bytes = Convert.FromHexString(key.Replace(" ", string.Empty, StringComparison.Ordinal));
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void Picc(string value, DESFireKeyType type)
    {
        var fingerprint = Fingerprint(value);
        firstPicc ??= fingerprint;
        picc ??= fingerprint;
        Check(picc == fingerprint && type == (changed ? DESFireKeyType.DF_KEY_AES : DESFireKeyType.DF_KEY_DES));
    }

    private void App(int aid, int number, string value, DESFireKeyType type)
    {
        Check(flow.Files.Any(f => f.Aid == aid) && applications.Contains(aid) &&
            number is >= 0 and <= 2 && type == DESFireKeyType.DF_KEY_AES);
        var fingerprint = Fingerprint(value);
        transport ??= fingerprint;
        Check(fingerprint == slots.GetValueOrDefault((aid, number), transport));
    }

    public override bool IsConnected => true;
    public override Task<ERROR> ConnectAsync() => Task.FromResult(ERROR.NoError);
    public override Task<ERROR> ReadChipPublic()
    {
        if (remove)
        {
            remove = false;
            observations++;
            if (scenario != "flow-held")
            {
                if (LostBackup is { } lost)
                {
                    // Simulate an acknowledged backup write visible in the first
                    // session only. Do not model a specific reader or driver.
                    var target = files[lost];
                    Check(beforeWrite is not null && target.DirectReads == 1 && target.Writes == 1 &&
                        Convert.ToHexString(target.Data) == target.Target.Hex);
                    target.Data = beforeWrite!;
                    beforeWrite = null;
                }
                GenericChip = null;
                DesfireChip = null;
                MifareDESFireData = null;
                reapply = true;
                return Task.FromResult(ERROR.NoError);
            }
        }
        else if (reapply)
        {
            reapply = false;
            observations++;
            swapped = scenario == "flow-other";
        }
        GenericChip = new MifareDesfireChipModel(uid, CARD_TYPE.DESFireEV1);
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> GetMiFareDESFireChipAppIDs(string master, DESFireKeyType type)
    {
        if (implicitProbe)
        {
            implicitProbe = false;
            probes++;
        }
        else
        {
            Picc(master, type);
            directoryChecks++;
        }
        DesfireChip = new MifareDesfireChipModel(uid, CARD_TYPE.DESFireEV1);
        foreach (var aid in applications) DesfireChip.AppList.Add(new MifareDesfireAppModel((uint)aid));
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<OperationResult> CreateMifareDesfireApplication(string key, DESFireKeySettings settings,
        DESFireKeyType piccType, DESFireKeyType type, int count, int aid, bool authenticateToPICCFirst = true)
    {
        Check(!applications.Contains(aid) && flow.Mastering && !swapped && directoryChecks == 1 + 2 * created &&
            aid == flow.Files.Select(f => f.Aid).Distinct().ElementAt(created) &&
            count == 3 && type == DESFireKeyType.DF_KEY_AES && (byte)settings == KeySettings);
        Picc(key, piccType);
        applications.Add(aid);
        created++;
        return Task.FromResult(OperationResult.Success(ERROR.NoError));
    }

    private void CheckRights(DESFireAccessRights rights, EncryptionMode mode, SyntheticFile? final = null)
    {
        Check((int)rights.readAccess == (final?.Read ?? 0) && (int)rights.writeAccess == (final?.Write ?? 0) &&
            (int)rights.changeAccess == 0 && (int)rights.readAndWriteAccess == 0 &&
            mode == (final is null ? EncryptionMode.CM_PLAIN : EncryptionMode.CM_ENCRYPT));
    }

    public override Task<ERROR> CreateMifareDesfireFile(string master, DESFireKeyType type, FileType_MifareDesfireFileType fileType,
        DESFireAccessRights rights, EncryptionMode mode, int aid, int file, int size, int min = 0, int max = 1000,
        int initial = 0, bool limited = false, int records = 100)
    {
        App(aid, 0, master, type);
        var target = flow.Files.Single(f => f.Aid == aid && f.Id == file);
        Check(created > 0 && size == target.Size && (int)fileType == (target.Backup ? 1 : 0) && !files.ContainsKey((aid, file)));
        CheckRights(rights, mode);
        files.Add((aid, file), new FileState(target, false));
        fileCreated++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> ChangeMifareDesfireFileSettings(string change, DESFireKeyType type, int number,
        DESFireAccessRights rights, EncryptionMode mode, int aid = 0, int file = 0)
    {
        App(aid, number, change, type);
        var state = files[(aid, file)];
        Check(number == 0 && !state.Hardened && state.ZeroWrites == 1 && state.InitialReads == 1);
        CheckRights(rights, mode, state.Target);
        state.Hardened = true;
        fileChanged++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> WriteMiFareDESFireChipFile(string key, DESFireKeyType type, int number,
        EncryptionMode mode, int file, int aid, byte[] data)
    {
        App(aid, number, key, type);
        var state = files[(aid, file)];
        Check(!swapped && data.Length == state.Target.Size && number == (state.Hardened ? state.Target.Write : 0) &&
            mode == (state.Hardened ? EncryptionMode.CM_ENCRYPT : EncryptionMode.CM_PLAIN));
        if (state.Hardened)
        {
            Check(initialReads == flow.Files.Length * (flow.Mastering ? 2 : 1) && state.Writes == 0 &&
                state.InitialReads == (flow.Mastering ? 2 : 1) && Convert.ToHexString(data) == state.Target.Hex);
            if (LostBackup == (aid, file))
            {
                Check(state.Target.Backup && beforeWrite is null && state.Data.All(b => b == 0));
                beforeWrite = state.Data.ToArray();
            }
            state.Writes++;
            payloadWrites++;
        }
        else
        {
            Check(state.ZeroWrites == 0 && data.All(b => b == 0));
            state.ZeroWrites++;
            initialWrites++;
        }
        state.Data = data.ToArray();
        // The card has already changed. No second write may follow a missing acknowledgement.
        return Task.FromResult(scenario == "flow-uncertain" ? ERROR.TransportError : ERROR.NoError);
    }

    public override Task<ERROR> ReadMiFareDESFireChipFile(string key, DESFireKeyType type, int number,
        EncryptionMode mode, int file, int aid, int size)
    {
        App(aid, number, key, type);
        var state = files[(aid, file)];
        Check(!swapped && size == state.Target.Size && number == (state.Hardened ? state.Target.Read : 0) &&
            mode == (state.Hardened ? EncryptionMode.CM_ENCRYPT : EncryptionMode.CM_PLAIN));
        var read = state.Data.ToArray();
        if (state.Writes == 0)
        {
            state.InitialReads++;
            initialReads++;
        }
        else if (!activated.Contains(aid))
        {
            Check(state.DirectReads == 0 && !slots.Keys.Any(slot => slot.Aid == aid));
            state.DirectReads++;
            directReads++;
            if (scenario == "flow-immediate") read[0] ^= 1;
        }
        else
        {
            Check(observations == 2 && activated.Count == flow.Files.Select(f => f.Aid).Distinct().Count() &&
                appChanges == 3 * activated.Count && settingsChanges == activated.Count + (flow.Extension ? 0 : 1));
            Check(state.DirectReads == 1 && state.FinalReads < 2);
            state.FinalReads++;
            finalReads++;
            if (scenario == "flow-independent" || scenario == "flow-second" && finalReads == 2) read[^1] ^= 1;
            if (scenario == "flow-multi-crossed" && aid == SyntheticCodingFlow.Second && file == 3)
                read = files[(flow.Aid, file)].Data.ToArray();
        }
        MifareDESFireData = read;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> ChangeMifareDesfireKeyAsync(uint aid, byte number, DESFireKeyType nextType,
        string oldKey, string nextKey, byte nextVersion, string master, DESFireKeyType masterType, DESFireKeySettings settings)
    {
        Check(!swapped && nextType == DESFireKeyType.DF_KEY_AES && verified == appChanges &&
            flow.Files.Where(f => aid == 0 || f.Aid == aid).All(f => files[(f.Aid, f.Id)].DirectReads == 1));
        string next = Fingerprint(nextKey);
        if (aid == 0)
        {
            Check(!flow.Extension && !changed && number == 0 && appChanges == 3 * activated.Count &&
                settingsChanges == activated.Count && flow.Files.All(f => activated.Contains(f.Aid)));
            Picc(oldKey, masterType);
            Picc(master, masterType);
            Check(picc != next);
            picc = next;
            changed = true;
        }
        else
        {
            Check(!activated.Contains((int)aid) && flow.Files.Any(f => f.Aid == aid) &&
                order[appChanges % 3] == number && appChanges / 3 == activated.Count);
            App((int)aid, number, oldKey, masterType);
            App((int)aid, flow.Extension ? number : 0, master, masterType);
            Check(transport != next && !slots.ContainsValue(next));
            slots.Add(((int)aid, number), next);
            appChanges++;
        }
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> VerifyMifareDesfireKeyChange(string key, DESFireKeyType type, int number, int aid = 0)
    {
        if (aid == 0) { Check(changed && number == 0); Picc(key, type); }
        else { Check(slots.ContainsKey((aid, number))); App(aid, number, key, type); }
        verified++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> ChangeMifareDesfireApplicationKeySettings(string current, int number, DESFireKeyType type,
        int aid, DESFireKeySettings settings)
    {
        Check(number == 0 && appChanges > 0 && appChanges % 3 == 0);
        if (aid == 0)
        {
            Check(changed && !flow.Extension && verified == appChanges + 1 && (byte)settings == 0x0F);
            Picc(current, type);
        }
        else
        {
            Check(verified == appChanges && slots.Keys.Count(slot => slot.Aid == aid) == 3 &&
                (byte)settings == (flow.Extension ? 0xEB : 0x0B) && activated.Add(aid));
            App(aid, number, current, type);
            KeySettings = (byte)settings;
        }
        settingsChanges++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<OperationResult> GetMifareDesfireAppSettings(string key, DESFireKeyType type, int number, int aid,
        bool authenticateBeforeReading = true)
    {
        App(aid, number, key, type);
        Check(number == 0);
        return base.GetMifareDesfireAppSettings(key, type, number, aid, authenticateBeforeReading);
    }

    public override Task<ERROR> AuthToMifareDesfireApplication(string key, DESFireKeyType type, int number, int aid)
    {
        if (aid == 0) Picc(key, type);
        else App(aid, number, key, type);
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> GetMifareDesfireFileSettings(string key, DESFireKeyType type, int number = 0, int aid = 0, int file = 0)
    {
        App(aid, number, key, type);
        var state = files[(aid, file)];
        Check(state.Hardened && number == 0 && state.FinalReads == 2 && activated.Contains(aid));
        settingsReads++;
        var backup = state.Target.Backup;
        if (scenario == "flow-multi-type" && aid == SyntheticCodingFlow.Second && file == 3)
        {
            Check(backup);
            backup = false;
        }
        DesfireFileSettings = new DESFireFileSettings
        {
            FileType = (byte)(backup ? 1 : 0), comSett = 3,
            accessRights = [(byte)((state.Target.Write << 4) | state.Target.Read), 0x00],
            dataFile = new DataFileSetting
            {
                fileSize = scenario switch
                {
                    "flow-metadata" => 9u,
                    "flow-backup-size" => 0u,
                    _ => (uint)state.Target.Size
                }
            }
        };
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> CommitTransactionAsync() => Task.FromResult(ERROR.NoError);
    public override Task<byte> MifareDesfire_GetKeyVersionAsync(byte keyNo) => Task.FromResult((byte)0);
    public override Task<ERROR> FormatDesfireCard(string key, DESFireKeyType type) => Forbidden();
    public override Task<ERROR> DeleteMifareDesfireApplication(string key, DESFireKeyType type, uint aid,
        DesfireDeleteAuthMethod authMethod = DesfireDeleteAuthMethod.PiccMasterKey) => Forbidden();
    public override Task<ERROR> DeleteMifareDesfireFile(string key, DESFireKeyType type, int aid = 0, int file = 0) => Forbidden();
    public override Task<ERROR> GetMifareDesfireFileList(string key, DESFireKeyType type, int number = 0, int aid = 0) => Forbidden();

    private Task<ERROR> Forbidden()
    {
        unexpected++;
        throw new InvalidOperationException("Operation outside the synthetic flow.");
    }

    internal void CheckFinalState()
    {
        var targets = flow.Files;
        int apps = targets.Select(f => f.Aid).Distinct().Count();
        int count = targets.Length;
        bool occupied = scenario is "flow-occupied" or "flow-multi-occupied";
        bool mastered = flow.Mastering && scenario != "flow-collision";
        bool written = !occupied && scenario is not ("flow-collision" or "flow-swapped" or "flow-denied" or "flow-project-edit" or "flow-cancel");
        bool partialApp = scenario == "flow-multi-revoked";
        bool keys = written && !partialApp && scenario is not ("flow-uncertain" or "flow-immediate" or
            "flow-revoked" or "flow-revision" or "flow-partial-key");
        var partial = scenario == "flow-partial-key" ? 1 : partialApp ? 3 : 0;
        bool metadata = flow.Complete || scenario is "flow-metadata" or "flow-backup-size" or "flow-multi-type";
        Check(unexpected == 0 && !implicitProbe);
        Check(created == (mastered ? apps : 0) && fileCreated == (mastered ? count : 0) &&
            initialWrites == fileCreated && fileChanged == fileCreated);
        Check(directoryChecks == (occupied ? 0 : scenario == "flow-collision" ? 1 : apps * (mastered ? 3 : 1)));
        Check(initialReads == (scenario == "flow-collision" ? 0 : scenario == "flow-multi-occupied" ? 2 : count + fileCreated));
        Check(payloadWrites == (partialApp ? 1 : written ? count : 0) &&
            directReads == (scenario == "flow-uncertain" ? 0 : payloadWrites));
        Check(appChanges == (keys ? 3 * apps : partial) && activated.Count == (keys ? apps : partialApp ? 1 : 0));
        Check(changed == (keys && !flow.Extension));
        Check(verified == appChanges + (changed ? 1 : 0) && settingsChanges == activated.Count + (changed ? 1 : 0));
        Check(observations == (!keys ? 0 : scenario == "flow-held" ? 1 : 2));
        Check(finalReads == (metadata ? 2 * count : scenario is "flow-second" or "flow-multi-crossed" or "flow-multi-backup-lost" ? 2 :
            scenario is "flow-independent" or "flow-backup-lost" ? 1 : 0));
        Check(settingsReads == (metadata ? count : 0));
        if (flow.Extension)
            Check(files[(0x010203, 3)].Data.SequenceEqual(original) && firstPicc is not null && picc == firstPicc);
        if (written)
            foreach (var target in targets)
            {
                var state = files[(target.Aid, target.Id)];
                if (LostBackup == (target.Aid, target.Id))
                    Check(target.Backup && beforeWrite is null && state.Writes == 1 && state.Data.All(b => b == 0));
                else if (partialApp && target.Aid == SyntheticCodingFlow.Second)
                    Check(state.Writes == 0 && state.Data.All(b => b == 0));
                else
                    Check(state.Writes == 1 && Convert.ToHexString(state.Data) == target.Hex);
                if (metadata) Check(state.FinalReads == 2);
            }
    }
}
