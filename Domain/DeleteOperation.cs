namespace CanvasApp.Wpf.Domain;

public sealed record DeletedItemEntry(
    CanvasModel Canvas,
    ItemModel Item,
    int OriginalIndex);

public sealed record DeletedCanvasEntry(
    CanvasModel Canvas,
    int OriginalIndex);

public sealed class DeleteOperation
{
    public DeleteOperation(
        IReadOnlyList<DeletedCanvasEntry> canvases,
        IReadOnlyList<DeletedItemEntry> items)
    {
        Canvases = canvases.ToArray();
        Items = items.ToArray();
    }

    public IReadOnlyList<DeletedCanvasEntry> Canvases { get; }

    public IReadOnlyList<DeletedItemEntry> Items { get; }

    public IReadOnlyList<Guid> CanvasIds => Canvases.Select(entry => entry.Canvas.Id).ToArray();

    public IReadOnlyList<Guid> ItemIds => Items.Select(entry => entry.Item.Id).ToArray();

    public long EstimatedManagedBytes =>
        Canvases
            .SelectMany(entry => entry.Canvas.Items)
            .Concat(Items.Select(entry => entry.Item))
            .Sum(ResourceAccounting.Estimate);

    public static DeleteOperation ForCanvas(DeletedCanvasEntry canvas)
    {
        return new DeleteOperation(new[] { canvas }, Array.Empty<DeletedItemEntry>());
    }

    public static DeleteOperation ForItems(IEnumerable<DeletedItemEntry> items)
    {
        return new DeleteOperation(Array.Empty<DeletedCanvasEntry>(), items.ToArray());
    }
}
