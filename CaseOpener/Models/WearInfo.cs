namespace CaseOpener.Models;

/// <summary>The five CS2 wear grades, best to worst, with a typical float for items created by hand.</summary>
public static class WearInfo
{
    public static readonly IReadOnlyList<string> Names = new[]
    {
        "Factory New", "Minimal Wear", "Field-Tested", "Well-Worn", "Battle-Scarred"
    };

    /// <summary>Middle of the grade's float range (used when an item is added manually).</summary>
    public static double TypicalFloat(string wear) => wear switch
    {
        "Factory New" => 0.035,
        "Minimal Wear" => 0.11,
        "Field-Tested" => 0.26,
        "Well-Worn" => 0.415,
        _ => 0.725
    };
}
