namespace CanvasApp.Wpf.Domain;

public enum ItemKind
{
    Text,
    Image,
    File,
    Generic
}

public readonly record struct WorldPoint(double X, double Y);

public readonly record struct WorldSize(double Width, double Height);

public readonly record struct WorldRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool Intersects(WorldRect other)
    {
        return X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;
    }
}

public abstract class ItemModel
{
    protected ItemModel(ItemKind kind, WorldPoint position, WorldSize size)
    {
        Kind = kind;
        Position = position;
        Size = size;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public ItemKind Kind { get; }

    public WorldPoint Position { get; set; }

    public WorldSize Size { get; set; }

    public WorldRect Bounds => new(Position.X, Position.Y, Size.Width, Size.Height);

    public double Opacity { get; set; } = 1.0;

    public int ZIndex { get; set; }
}

public sealed class TextItemModel : ItemModel
{
    public TextItemModel(string markdownSource, WorldPoint position, WorldSize size)
        : base(ItemKind.Text, position, size)
    {
        MarkdownSource = markdownSource;
    }

    public string MarkdownSource { get; set; }
}

public sealed record InMemoryImageResource(byte[] PngData, int PixelWidth, int PixelHeight)
{
    public long EstimatedBytes => PngData.LongLength;
}

public sealed class ImageItemModel : ItemModel
{
    public ImageItemModel(
        string? path,
        WorldPoint position,
        WorldSize size,
        InMemoryImageResource? inMemoryResource = null)
        : base(ItemKind.Image, position, size)
    {
        Path = path;
        InMemoryResource = inMemoryResource;
    }

    public string? Path { get; }

    public InMemoryImageResource? InMemoryResource { get; }
}

public sealed class FileItemModel : ItemModel
{
    public FileItemModel(string path, WorldPoint position, WorldSize size)
        : base(ItemKind.File, position, size)
    {
        Path = path;
    }

    public string Path { get; }
}

public sealed class GenericItemModel : ItemModel
{
    public GenericItemModel(string description, WorldPoint position, WorldSize size)
        : base(ItemKind.Generic, position, size)
    {
        Description = description;
    }

    public string Description { get; }
}
