using System.Collections.Specialized;
using System.Collections.ObjectModel;

namespace CanvasApp.Wpf.Domain;

public sealed class CanvasChangedEventArgs(Guid canvasId) : EventArgs
{
    public Guid CanvasId { get; } = canvasId;
}

public sealed class Session
{
    private int _nextCanvasNumber = 1;

    public ObservableCollection<CanvasModel> Canvases { get; } = new();

    public ObservableCollection<WindowViewState> Windows { get; } = new();

    public Stack<DeleteOperation> DeleteHistory { get; } = new();

    public event EventHandler<CanvasChangedEventArgs>? CanvasChanged;

    public event EventHandler? DeleteHistoryChanged;

    public long ManagedContentBytes =>
        ResourceAccounting.Estimate(Canvases.SelectMany(canvas => canvas.Items)) +
        DeleteHistory.Sum(operation => operation.EstimatedManagedBytes);

    public long ManagedContentBytesAfterClearingDeleteHistory =>
        ResourceAccounting.Estimate(Canvases.SelectMany(canvas => canvas.Items));

    public CanvasModel CreateCanvas(string? title = null)
    {
        var canvas = new CanvasModel(title ?? $"Canvas {_nextCanvasNumber++}");
        canvas.Items.CollectionChanged += (_, _) => NotifyCanvasChanged(canvas.Id);
        Canvases.Add(canvas);
        return canvas;
    }

    public WindowViewState CreateWindowForNewCanvas()
    {
        return CreateWindow(CreateCanvas());
    }

    public WindowViewState CreateWindow(CanvasModel canvas)
    {
        if (!Canvases.Contains(canvas))
        {
            throw new InvalidOperationException("A Window can only display a Canvas owned by its Session.");
        }

        var viewState = new WindowViewState(canvas.Id);
        Windows.Add(viewState);
        return viewState;
    }

    public bool CloseWindow(WindowViewState viewState)
    {
        return Windows.Remove(viewState);
    }

    public CanvasModel? FindCanvas(Guid canvasId)
    {
        return Canvases.FirstOrDefault(canvas => canvas.Id == canvasId);
    }

    public void NotifyCanvasChanged(Guid canvasId)
    {
        if (FindCanvas(canvasId) is not null)
        {
            CanvasChanged?.Invoke(this, new CanvasChangedEventArgs(canvasId));
        }
    }

    public DeleteOperation? DeleteItems(CanvasModel canvas, IEnumerable<Guid> itemIds)
    {
        if (!Canvases.Contains(canvas))
        {
            return null;
        }

        var requestedIds = itemIds.ToHashSet();
        var entries = canvas.Items
            .Select((item, index) => new DeletedItemEntry(canvas, item, index))
            .Where(entry => requestedIds.Contains(entry.Item.Id))
            .ToArray();
        if (entries.Length == 0)
        {
            return null;
        }

        foreach (var entry in entries.OrderByDescending(entry => entry.OriginalIndex))
        {
            canvas.Items.RemoveAt(entry.OriginalIndex);
        }

        var operation = DeleteOperation.ForItems(entries);
        DeleteHistory.Push(operation);
        DeleteHistoryChanged?.Invoke(this, EventArgs.Empty);
        NotifyCanvasChanged(canvas.Id);
        return operation;
    }

    public DeleteOperation? DeleteCanvas(CanvasModel canvas)
    {
        var index = Canvases.IndexOf(canvas);
        if (index < 0)
        {
            return null;
        }

        Canvases.RemoveAt(index);
        var operation = DeleteOperation.ForCanvas(new DeletedCanvasEntry(canvas, index));
        DeleteHistory.Push(operation);
        DeleteHistoryChanged?.Invoke(this, EventArgs.Empty);

        if (Canvases.Count == 0)
        {
            CreateCanvas();
        }

        return operation;
    }

    public DeleteOperation? RestoreLatestDelete()
    {
        if (DeleteHistory.Count == 0)
        {
            return null;
        }

        var operation = DeleteHistory.Pop();
        if (operation.Canvases.Count > 0)
        {
            foreach (var entry in operation.Canvases.OrderBy(entry => entry.OriginalIndex))
            {
                if (Canvases.Contains(entry.Canvas))
                {
                    continue;
                }

                var index = Math.Clamp(entry.OriginalIndex, 0, Canvases.Count);
                Canvases.Insert(index, entry.Canvas);
            }
        }
        else
        {
            foreach (var canvasGroup in operation.Items.GroupBy(entry => entry.Canvas))
            {
                if (!Canvases.Contains(canvasGroup.Key))
                {
                    continue;
                }

                foreach (var entry in canvasGroup.OrderBy(entry => entry.OriginalIndex))
                {
                    if (canvasGroup.Key.Items.Contains(entry.Item))
                    {
                        continue;
                    }

                    var index = Math.Clamp(entry.OriginalIndex, 0, canvasGroup.Key.Items.Count);
                    canvasGroup.Key.Items.Insert(index, entry.Item);
                }

                NotifyCanvasChanged(canvasGroup.Key.Id);
            }
        }

        DeleteHistoryChanged?.Invoke(this, EventArgs.Empty);
        return operation;
    }

    public bool ClearDeleteHistory()
    {
        if (DeleteHistory.Count == 0)
        {
            return false;
        }

        DeleteHistory.Clear();
        DeleteHistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
