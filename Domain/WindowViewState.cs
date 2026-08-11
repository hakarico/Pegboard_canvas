namespace CanvasApp.Wpf.Domain;

public enum GridPattern
{
    Dots,
    DiagonalLines
}

public sealed class WindowViewState
{
    private readonly HashSet<Guid> _selectedItemIds = new();

    internal WindowViewState(Guid activeCanvasId)
    {
        ActiveCanvasId = activeCanvasId;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public Guid ActiveCanvasId { get; private set; }

    public double PanX { get; set; }

    public double PanY { get; set; }

    public double Zoom { get; set; } = 1.0;

    public double GridOpacity { get; set; } = 0.64;

    public bool AlwaysOnTop { get; set; }

    public double GridSpacing { get; set; } = 12;

    public GridPattern GridPattern { get; set; } = GridPattern.Dots;

    public IReadOnlyCollection<Guid> SelectedItemIds => _selectedItemIds;

    public Guid? HoveredItemId { get; private set; }

    public bool IsItemSelected(Guid itemId) => _selectedItemIds.Contains(itemId);

    public void SelectOnly(Guid itemId)
    {
        _selectedItemIds.Clear();
        _selectedItemIds.Add(itemId);
    }

    public void ToggleItemSelection(Guid itemId)
    {
        if (!_selectedItemIds.Add(itemId))
        {
            _selectedItemIds.Remove(itemId);
        }
    }

    public void SetSelection(IEnumerable<Guid> itemIds)
    {
        _selectedItemIds.Clear();
        foreach (var itemId in itemIds)
        {
            _selectedItemIds.Add(itemId);
        }
    }

    public void ClearSelection() => _selectedItemIds.Clear();

    public void SetHoveredItem(Guid? itemId) => HoveredItemId = itemId;

    public void ActivateCanvas(Guid canvasId)
    {
        ActiveCanvasId = canvasId;
    }
}
