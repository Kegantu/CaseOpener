namespace CaseOpener.Models;

/// <summary>
/// One owned skin as the UI sees it. Immutable: to change it, create a modified copy with <c>with</c>
/// (see InventoryService.UpdateAsync). The database row is <c>InventoryItemEntity</c>.
/// </summary>
public sealed record InventoryItem(
    Guid Id,
    SkinItem Item,
    double Float,
    string Wear,
    bool StatTrak,
    string CaseName,
    DateTime ObtainedAt,
    int Value,
    string Nickname = "",
    string PrivateNote = "")
{
    public Rarity Rarity => Item.Rarity;
    public string Subtitle => $"{Wear} · {Float:0.0000}";
    public string FromText => $"From {CaseName}";
    public string DisplayName => (StatTrak ? "StatTrak™ " : "") + Item.FullName;
    public string SellText => $"Sell  ◆ {Value:N0}";

    public bool HasNickname => !string.IsNullOrWhiteSpace(Nickname);
    public string NicknameText => HasNickname ? $"“{Nickname}”" : string.Empty;

    public static InventoryItem From(DropResult drop, string caseName, int value) =>
        new(Guid.NewGuid(), drop.Item, drop.Float, drop.Wear, drop.StatTrak, caseName, DateTime.Now, value);
}
