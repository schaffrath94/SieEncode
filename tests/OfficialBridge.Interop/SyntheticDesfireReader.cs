// Test assembly only. A single fixed application and file, no reader backend.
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
    private readonly Dictionary<int, byte[]> files = new();
    private readonly Dictionary<int, string> slots = new();
    private bool target;
    private bool hardened;
    private bool changed;
    private string? transport;
    private string? picc;
    private string? firstPicc;
    private bool implicitProbe;
    private bool remove;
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
        if (flow.Extension) files.Add(0x010203, original.ToArray());
        target = hardened = !flow.Mastering || scenario == "flow-collision";
        if (target) files.Add(flow.Aid, new byte[8]);
        if (scenario == "flow-occupied") files[flow.Aid][0] = 1;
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
        Check(aid == flow.Aid && target && number is >= 0 and <= 2 && type == DESFireKeyType.DF_KEY_AES);
        var fingerprint = Fingerprint(value);
        transport ??= fingerprint;
        Check(fingerprint == slots.GetValueOrDefault(number, transport));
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
        if (flow.Extension) DesfireChip.AppList.Add(new MifareDesfireAppModel(0x010203));
        if (target) DesfireChip.AppList.Add(new MifareDesfireAppModel((uint)flow.Aid));
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<OperationResult> CreateMifareDesfireApplication(string key, DESFireKeySettings settings,
        DESFireKeyType piccType, DESFireKeyType type, int count, int aid, bool authenticateToPICCFirst = true)
    {
        Check(!target && flow.Mastering && !swapped && directoryChecks == 1 && aid == flow.Aid &&
            count == 3 && type == DESFireKeyType.DF_KEY_AES && (byte)settings == KeySettings);
        Picc(key, piccType);
        target = true;
        created++;
        return Task.FromResult(OperationResult.Success(ERROR.NoError));
    }

    private void CheckRights(DESFireAccessRights rights, EncryptionMode mode, bool final)
    {
        Check((int)rights.readAccess == (final ? 2 : 0) && (int)rights.writeAccess == (final ? 1 : 0) &&
            (int)rights.changeAccess == 0 && (int)rights.readAndWriteAccess == 0 &&
            mode == (final ? EncryptionMode.CM_ENCRYPT : EncryptionMode.CM_PLAIN));
    }

    public override Task<ERROR> CreateMifareDesfireFile(string master, DESFireKeyType type, FileType_MifareDesfireFileType fileType,
        DESFireAccessRights rights, EncryptionMode mode, int aid, int file, int size, int min = 0, int max = 1000,
        int initial = 0, bool limited = false, int records = 100)
    {
        App(aid, 0, master, type);
        Check(created == 1 && file == 3 && size == 8 && (int)fileType == (flow.Extension ? 1 : 0) && !files.ContainsKey(aid));
        CheckRights(rights, mode, false);
        files.Add(aid, new byte[8]);
        fileCreated++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> ChangeMifareDesfireFileSettings(string change, DESFireKeyType type, int number,
        DESFireAccessRights rights, EncryptionMode mode, int aid = 0, int file = 0)
    {
        App(aid, number, change, type);
        Check(file == 3 && number == 0 && !hardened && initialWrites == 1 && initialReads == 1);
        CheckRights(rights, mode, true);
        hardened = true;
        fileChanged++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> WriteMiFareDESFireChipFile(string key, DESFireKeyType type, int number,
        EncryptionMode mode, int file, int aid, byte[] data)
    {
        App(aid, number, key, type);
        Check(!swapped && file == 3 && data.Length == 8 && number == (hardened ? 1 : 0) &&
            mode == (hardened ? EncryptionMode.CM_ENCRYPT : EncryptionMode.CM_PLAIN) && files.ContainsKey(aid));
        if (hardened)
        {
            Check(initialReads == (flow.Mastering ? 2 : 1) && payloadWrites == 0 &&
                Convert.ToHexString(data) == "0123456789ABCDEF");
            payloadWrites++;
        }
        else
        {
            Check(initialWrites == 0 && data.All(b => b == 0));
            initialWrites++;
        }
        files[aid] = data.ToArray();
        // The card has already changed. No second write may follow a missing acknowledgement.
        return Task.FromResult(scenario == "flow-uncertain" ? ERROR.TransportError : ERROR.NoError);
    }

    public override Task<ERROR> ReadMiFareDESFireChipFile(string key, DESFireKeyType type, int number,
        EncryptionMode mode, int file, int aid, int size)
    {
        App(aid, number, key, type);
        Check(!swapped && file == 3 && size == 8 && number == (hardened ? 2 : 0) &&
            mode == (hardened ? EncryptionMode.CM_ENCRYPT : EncryptionMode.CM_PLAIN));
        var read = files[aid].ToArray();
        if (payloadWrites == 0) initialReads++;
        else if (appChanges == 0)
        {
            directReads++;
            if (scenario == "flow-immediate") read[0] ^= 1;
        }
        else
        {
            Check(observations == 2 && appChanges == 3 && settingsChanges == (flow.Extension ? 1 : 2));
            finalReads++;
            if (scenario == "flow-independent" || scenario == "flow-second" && finalReads == 2) read[^1] ^= 1;
        }
        MifareDESFireData = read;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> ChangeMifareDesfireKeyAsync(uint aid, byte number, DESFireKeyType nextType,
        string oldKey, string nextKey, byte nextVersion, string master, DESFireKeyType masterType, DESFireKeySettings settings)
    {
        Check(!swapped && directReads == 1 && nextType == DESFireKeyType.DF_KEY_AES);
        string next = Fingerprint(nextKey);
        if (aid == 0)
        {
            Check(!flow.Extension && !changed && number == 0 && appChanges == 3 && settingsChanges == 1);
            Picc(oldKey, masterType);
            Picc(master, masterType);
            Check(picc != next);
            picc = next;
            changed = true;
        }
        else
        {
            Check(aid == flow.Aid && appChanges < 3 && order[appChanges] == number && verified == appChanges);
            App((int)aid, number, oldKey, masterType);
            App((int)aid, flow.Extension ? number : 0, master, masterType);
            Check(transport != next && !slots.ContainsValue(next));
            slots.Add(number, next);
            appChanges++;
        }
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> VerifyMifareDesfireKeyChange(string key, DESFireKeyType type, int number, int aid = 0)
    {
        if (aid == 0) { Check(changed && number == 0); Picc(key, type); }
        else { Check(slots.ContainsKey(number)); App(aid, number, key, type); }
        verified++;
        return Task.FromResult(ERROR.NoError);
    }

    public override Task<ERROR> ChangeMifareDesfireApplicationKeySettings(string current, int number, DESFireKeyType type,
        int aid, DESFireKeySettings settings)
    {
        Check(number == 0 && appChanges == 3);
        if (aid == 0)
        {
            Check(changed && !flow.Extension && verified == 4 && (byte)settings == 0x0F);
            Picc(current, type);
        }
        else
        {
            Check(verified == 3 && (byte)settings == (flow.Extension ? 0xEB : 0x0B));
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
        Check(hardened && file == 3 && number == 0 && files.ContainsKey(aid));
        settingsReads++;
        DesfireFileSettings = new DESFireFileSettings
        {
            FileType = (byte)(flow.Extension ? 1 : 0), comSett = 3, accessRights = [0x12, 0x00],
            dataFile = new DataFileSetting { fileSize = scenario == "flow-metadata" ? 9u : 8u }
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
        int mastering = flow.Mastering && scenario != "flow-collision" ? 1 : 0;
        bool written = scenario is not ("flow-collision" or "flow-swapped" or "flow-denied" or "flow-occupied" or "flow-project-edit");
        bool keys = written && scenario is not ("flow-uncertain" or "flow-immediate" or "flow-revoked" or
            "flow-revision" or "flow-partial-key");
        var partial = scenario == "flow-partial-key" ? 1 : 0;
        bool metadata = keys && scenario is not ("flow-held" or "flow-other" or "flow-independent" or "flow-second");
        Check(unexpected == 0 && !implicitProbe);
        Check(created == mastering && fileCreated == mastering && initialWrites == mastering && fileChanged == mastering);
        Check(directoryChecks == (scenario == "flow-occupied" ? 0 : 1 + 2 * mastering));
        Check(payloadWrites == (written ? 1 : 0) && directReads == (written && scenario != "flow-uncertain" ? 1 : 0));
        Check(appChanges == (keys ? 3 : partial) && settingsChanges == (keys ? flow.Extension ? 1 : 2 : 0));
        Check(verified == (keys ? flow.Extension ? 3 : 4 : partial) && changed == (keys && !flow.Extension));
        Check(observations == (!keys ? 0 : scenario == "flow-held" ? 1 : 2));
        Check(finalReads == (metadata || scenario == "flow-second" ? 2 : scenario == "flow-independent" ? 1 : 0));
        Check(settingsReads == (metadata ? 1 : 0));
        if (flow.Extension) Check(files[0x010203].SequenceEqual(original) && firstPicc is not null && picc == firstPicc);
        if (written) Check(Convert.ToHexString(files[flow.Aid]) == "0123456789ABCDEF");
    }
}
