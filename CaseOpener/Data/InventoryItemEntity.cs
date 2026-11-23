using SQLite;

namespace CaseOpener.Data;

/// <summary>
/// Table "InventoryItems": one row per skin the player owns.
/// <see cref="Uid"/> is the stable identity used for synchronisation with the server;
/// <see cref="Id"/> is only the local row number.
/// </summary>
[Table("InventoryItems")]
public class InventoryItemEntity
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    /// <summary>GUID as text. Unique, so the same item can never be stored (or synced) twice.</summary>
    [Indexed(Unique = true), MaxLength(36)]
    public string Uid { get; set; } = string.Empty;

    // --- the skin itself ---
    public string Weapon { get; set; } = string.Empty;
    public string Finish { get; set; } = string.Empty;
    public int Rarity { get; set; }                 // CaseOpener.Models.Rarity as int
    public string? ImageFile { get; set; }
    public double Float { get; set; }
    public string Wear { get; set; } = string.Empty;
    public bool StatTrak { get; set; }

    // --- ownership ---
    public string CaseName { get; set; } = string.Empty;
    public DateTime ObtainedAt { get; set; }
    public int Value { get; set; }                  // sell value in coins

    // --- editable by the player ---
    public string Nickname { get; set; } = string.Empty;

    /// <summary>The ONLY form of the private note that is written to the database: AES-GCM ciphertext.</summary>
    public string PrivateNoteEncrypted { get; set; } = string.Empty;

    /// <summary>Plain text of the private note. Never stored ([Ignore]); the repository fills it after decrypting.</summary>
    [Ignore]
    public string PrivateNote { get; set; } = string.Empty;

    /// <summary>UTC time of the last local change. Used for last-write-wins when syncing.</summary>
    public DateTime UpdatedAt { get; set; }
}
