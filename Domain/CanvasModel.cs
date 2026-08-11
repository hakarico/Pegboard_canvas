using System.Collections.ObjectModel;

namespace CanvasApp.Wpf.Domain;

public sealed class CanvasModel
{
    public CanvasModel(string title)
    {
        Title = title;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public string Title { get; }

    public ObservableCollection<ItemModel> Items { get; } = new();
}
