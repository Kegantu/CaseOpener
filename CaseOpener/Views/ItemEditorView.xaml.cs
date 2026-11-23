namespace CaseOpener.Views;

public partial class ItemEditorView : ContentView
{
    private const double PanelMaxWidth = 460;
    private const double PanelMaxHeight = 640;
    private const double PanelMargin = 20;

    public ItemEditorView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdatePanelSize();
    }

    /// <summary>Panel = window size minus margin, capped at the maximum, always centred.</summary>
    private void UpdatePanelSize()
    {
        if (Width <= 0 || Height <= 0) return;

        var width = Math.Min(PanelMaxWidth, Width - PanelMargin * 2);
        var height = Math.Min(PanelMaxHeight, Height - PanelMargin * 2);

        if (width > 0) Panel.WidthRequest = width;
        if (height > 0) Panel.HeightRequest = height;
    }
}
