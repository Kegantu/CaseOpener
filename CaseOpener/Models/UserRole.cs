namespace CaseOpener.Models;

/// <summary>
/// The two roles of the app.
/// Player: opens cases, sells items, edits the nickname / note of own items.
/// Administrator: everything a player can do + adds and deletes items by hand, grants coins,
/// sees the Logs tab and the diagnostics tools.
/// </summary>
public enum UserRole
{
    Player,
    Administrator
}

public static class UserRoleExtensions
{
    public static string DisplayName(this UserRole role) => role switch
    {
        UserRole.Administrator => "Administrator",
        _ => "Player"
    };
}
