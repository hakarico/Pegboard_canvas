namespace CanvasApp.Wpf.Domain;

public static class ResourceAccounting
{
    public static long Estimate(ItemModel item)
    {
        return item is ImageItemModel { InMemoryResource: { } resource }
            ? resource.EstimatedBytes
            : 0;
    }

    public static long Estimate(IEnumerable<ItemModel> items)
    {
        return items.Sum(Estimate);
    }
}
