namespace RFiDGear.Builder.Runtime;

/// <summary>
/// Descriptive labels for the exact CARD_TYPE values reported by the pinned
/// RFiDGear 2.3.0. A size class in a name is neither measured nor free space.
/// Never used to authorize a task or to select a key.
/// </summary>
public sealed record OfficialReaderType(string Name, string? SizeClass = null)
{
    public static OfficialReaderType Describe(int code)
    {
        // Standalone LF / HF codes are not subtypes of the high-byte values.
        if (code is >= 0x40 and <= 0x5A) return new(LowFrequency[code - 0x40]);
        if (code is >= 0x80 and <= 0x8B) return new(HighFrequency[code - 0x80]);
        if (code < 0 || code > 0xFFFF || (code & 0xFF) != 0) return Unknown;
        var kind = code >> 8;
        var size = kind & 7;
        var prefix = (kind & 8) == 0 ? "" : "SmartMX · ";
        return kind switch
        {
            0x01 => new("Nicht spezifiziert"),
            0x10 => new("MIFARE Classic"),
            >= 0x11 and <= 0x13 or >= 0x19 and <= 0x1B =>
                new(prefix + "MIFARE Classic", ClassicSize(size)),
            0x20 => new("MIFARE SAM"),
            0x21 or 0x22 => new($"MIFARE SAM AV{size}"),
            0x30 => new("MIFARE Plus"),
            >= 0x31 and <= 0x33 => new("MIFARE Plus SL0", ClassicSize(size)),
            >= 0x34 and <= 0x36 => new("MIFARE Plus SL1", ClassicSize(size - 3)),
            >= 0x38 and <= 0x3A => new("MIFARE Plus SL2", ClassicSize(size + 1)),
            >= 0x3C and <= 0x3E => new("MIFARE Plus SL3", ClassicSize(size - 3)),
            // 0x4000 and 0x4800 also label a generic type. Do not infer a generation.
            0x40 or 0x48 => new(prefix + "MIFARE DESFire"),
            >= 0x41 and <= 0x44 or >= 0x49 and <= 0x4C =>
                new(prefix + "MIFARE DESFire EV0", size == 1 ? "256" : ClassicSize(size - 1)),
            0x50 => new("MIFARE DESFire EV1"),
            >= 0x51 and <= 0x54 or >= 0x59 and <= 0x5C =>
                new(prefix + "MIFARE DESFire EV1", size == 1 ? "256" : $"{1 << (size - 1)}K"),
            0x60 => new("MIFARE DESFire EV2"),
            0x70 => new("MIFARE DESFire EV3"),
            >= 0x61 and <= 0x65 or >= 0x69 and <= 0x6D or >= 0x71 and <= 0x75 or >= 0x79 and <= 0x7D =>
                new($"{prefix}MIFARE DESFire EV{(kind >> 4) - 4}", $"{1 << size}K"),
            0x80 => new("MIFARE DESFire Light"),
            0x90 => new("MIFARE Ultralight"),
            0x91 => new("MIFARE Ultralight C"),
            0x92 => new("MIFARE Ultralight EV1"),
            0x93 => new("MIFARE Ultralight EV1 MF0UL11"),
            0x94 => new("MIFARE Ultralight EV1 MF0UL21"),
            >= 0xA0 and <= 0xA6 => new($"NTAG {210 + size}"),
            0xAA => new("NTAG 424"),
            0xAB => new("NTAG 426"),
            0xB0 => new("MIFARE Mini"),
            _ => Unknown
        };
    }

    private static readonly string[] LowFrequency =
    [
        "EM4102", "HITAG 1/S", "HITAG 2", "EM4150", "AT5555", "ISO FDX-B", "EM4026", "HITAG U",
        "EM4305", "HID Prox", "TIRIS", "COTAG", "ioProx", "Inditag", "HoneyTag", "AWID",
        "G-Prox", "Pyramid", "Keri", "Deister", "Cardax", "Nedap", "PAC", "IDTECK", "UltraProx", "ICT", "ISONAS"
    ];
    private static readonly string[] HighFrequency =
    [
        "MIFARE", "ISO 14443 B", "ISO 15693", "LEGIC", "HID iCLASS", "FeliCa",
        "SRX", "NFC P2P", "BLE", "Topaz", "CTS", "LEGIC Connect"
    ];

    private static string ClassicSize(int index) => $"{1 << (index - 1)}K";
    private static readonly OfficialReaderType Unknown = new("Unbekannter Kartentyp");
}
