namespace CanvasApp.Wpf.Domain;

public static class CanvasNavigationMath
{
    public static int FindFallbackIndex(int deletedIndex, int remainingCount)
    {
        if (remainingCount <= 0)
        {
            return -1;
        }

        if (deletedIndex <= 0)
        {
            return 0;
        }

        return Math.Min(deletedIndex - 1, remainingCount - 1);
    }
}
