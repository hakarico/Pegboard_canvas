using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using CanvasApp.Wpf.Domain;
using CanvasApp.Wpf.Platform;
using CanvasApp.Wpf.UI;

namespace CanvasApp.Wpf;

public partial class MainWindow : Window
{
    private const double PanThreshold = 4;
    private const double TabDragThreshold = 10;
    private const double OverviewPadding = 36;
    private const int MaxClipboardImageBytes = 32 * 1024 * 1024;
    private const double PasteAnchorResetDistance = 48;
    private const double ResizeBorderHitThickness = 8;
    private const double ResizeCornerFraction = 0.15;
    private const double MediaResizeHitThickness = 10;
    private const double MediaResizeHitOutside = 4;
    private const double WindowResizeHitThickness = 6;
    private const double DeleteAreaOverlapRatio = 0.2;
    // Images use the default visible FileItem icon side as 1.0 unit.
    private const double DefaultVisibleFileIconUnit = 72;
    private const double ImagePreviewUnit = DefaultVisibleFileIconUnit;
    private const double MinImageResolution = 300;
    private const double MaxImageResolution = 2500;
    private const double MinImagePreviewScale = 0.8;
    private const double MaxImagePreviewScale = 3;
    private const double ImagePreviewHorizontalPadding = 16;
    private const double ImagePreviewVerticalPadding = 40;
    private const double MinGridSpacing = 8;
    private const double MaxGridSpacing = 26;
    private const double GridPatternStrokeThickness = 1;
    private const string InternalExternalDragFormat = "CanvasApp.Wpf.InternalExternalItemDrag";
    private static readonly Color GridPatternColor = Color.FromRgb(132, 149, 161);
    private static readonly Color ItemCaptionRestColor = Color.FromRgb(166, 157, 161);
    private static readonly Color ItemCaptionActiveColor = Color.FromRgb(224, 216, 219);
    private static readonly Color ItemCaptionUnderlineColor = Color.FromRgb(48, 56, 61);
    private static readonly Color ExternalDragArmedColor = Color.FromRgb(255, 163, 58);

    private readonly Session _session;
    private readonly WindowViewState _viewState;
    private readonly Action<CanvasModel, Point, Point>? _tearOutCanvas;
    private readonly Dictionary<Guid, Border> _itemElements = new();
    private readonly Dictionary<Guid, Border> _itemVisualSurfaces = new();
    private readonly Dictionary<Guid, TextBlock> _itemCaptions = new();
    private readonly Dictionary<Guid, Border> _itemCaptionUnderlines = new();
    private bool _viewInitialized;
    private bool _settingsOpen;
    private bool _panGestureActive;
    private bool _panGestureMoved;
    private Point _panStartPointer;
    private double _panStartX;
    private double _panStartY;
    private bool _itemDragActive;
    private bool _itemDragExternalEligible;
    private bool _itemDragExternalArmed;
    private bool _marqueeActive;
    private bool _marqueeMoved;
    private bool _marqueeAdditive;
    private HashSet<Guid> _marqueeBaseSelection = new();
    private bool _resizeActive;
    private Point _leftGestureStartPointer;
    private Dictionary<Guid, WorldPoint> _itemDragStartPositions = new();
    private ResizeHandle? _resizeHandle;
    private WorldPoint _resizeStartPosition;
    private WorldSize _resizeStartSize;
    private Guid? _editingItemId;
    private TextBox? _editingTextBox;
    private Dictionary<Guid, double> _itemDragTextScrollRatios = new();
    private Guid? _lastPasteCanvasId;
    private WorldPoint? _lastPasteAnchor;
    private string? _lastPasteFingerprint;
    private int _pasteRepeatIndex;
    private Guid? _tabDragCanvasId;
    private bool _tabDragSourceActive;
    private Point _tabDragStartPointer;
    private Point _tabDragAnchorOffset;
    private bool _tabDragMoved;
    private bool _suppressNextTabClick;
    private bool _deleteAreaPointerOver;
    private bool _deleteAreaDropTargetActive;
    private Window? _tabDragPreviewWindow;
    private Border? _tabDragPreviewSurface;
    private Guid? _tabDragPreviewCanvasId;
    private Button? _tabDragButton;
    private readonly HashSet<Guid> _externalDragArmedItemIds = new();
    private Window? _externalDragPreviewWindow;
    private Border? _externalDragPreviewSurface;
    private DispatcherTimer? _externalDragPreviewTimer;
    private bool _externalDragPreviewActive;
    private bool _rightDoubleArmHandled;
    private Guid? _rightClickItemId;

    private enum ResizeKind
    {
        TextBounds,
        MediaAspect
    }

    [Flags]
    private enum ResizeEdge
    {
        Left = 1,
        Right = 2,
        Top = 4,
        Bottom = 8,
        TopLeft = Top | Left,
        TopRight = Top | Right,
        BottomLeft = Bottom | Left,
        BottomRight = Bottom | Right
    }

    private sealed record ResizeHandle(Guid ItemId, ResizeKind Kind, ResizeEdge Edge);

    private sealed record ExternalItemDraft(
        ItemKind Kind,
        string? Text,
        string? Path,
        InMemoryImageResource? ImageResource,
        string Description);

    private sealed record ItemPreview(Border Element, Border VisualSurface);

    public MainWindow(
        Session session,
        WindowViewState viewState,
        Action<CanvasModel, Point, Point>? tearOutCanvas = null)
    {
        _session = session;
        _viewState = viewState;
        _tearOutCanvas = tearOutCanvas;
        ExternalDragTempStore.EnsureDirectory();
        var patternSettings = PatternSettingsStore.Load();
        _viewState.GridSpacing = patternSettings.Spacing;
        _viewState.GridOpacity = patternSettings.Opacity;
        InitializeComponent();
        InitializeIconVisuals();
        _session.Canvases.CollectionChanged += Canvases_OnChanged;
        _session.CanvasChanged += Session_OnCanvasChanged;
        _session.DeleteHistoryChanged += Session_OnDeleteHistoryChanged;
        _viewInitialized = true;
        GridSpacingSlider.Value = _viewState.GridSpacing;
        PatternOpacitySlider.Value = _viewState.GridOpacity;
        UpdatePatternChoiceVisual();
        Topmost = _viewState.AlwaysOnTop;
        if (_session.Windows.Count == 1)
        {
            EnsureDemoItems(_session.FindCanvas(_viewState.ActiveCanvasId));
        }
        RefreshCanvasTabs();
        RefreshCanvasItems();
        UpdateViewportVisual();
        UpdateReadouts();
        UpdateDeleteAreaVisual();
        ApplyGridSettings();
        ApplyPatternOpacitySetting();
        UpdateAlwaysOnTopVisual();
    }

    public WindowViewState ViewState => _viewState;

    private void Window_OnLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
        ApplyGridSettings();
        UpdatePatternExclusionClip();
    }

    private void Window_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdatePatternExclusionClip();
    }

    private void UpdatePatternExclusionClip()
    {
        if (DotGridSurface is null || RootSurface is null ||
            DotGridSurface.ActualWidth <= 0 || DotGridSurface.ActualHeight <= 0)
        {
            return;
        }

        Geometry patternClip = new RectangleGeometry(
            new Rect(0, 0, DotGridSurface.ActualWidth, DotGridSurface.ActualHeight));
        var patternOrigin = DotGridSurface
            .TransformToAncestor(RootSurface)
            .Transform(new Point(0, 0));

        foreach (var element in GetPatternExclusionElements())
        {
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
            {
                continue;
            }

            try
            {
                var topLeft = element.TransformToAncestor(RootSurface).Transform(new Point(0, 0));
                var exclusion = new Rect(
                    new Point(topLeft.X - patternOrigin.X, topLeft.Y - patternOrigin.Y),
                    new Size(element.ActualWidth, element.ActualHeight));
                exclusion.Inflate(1, 1);
                patternClip = new CombinedGeometry(
                    GeometryCombineMode.Exclude,
                    patternClip,
                    new RectangleGeometry(exclusion));
            }
            catch (InvalidOperationException)
            {
                return;
            }
        }

        DotGridSurface.Clip = patternClip;
    }

    private IEnumerable<FrameworkElement> GetPatternExclusionElements()
    {
        yield return NewCanvasButton;
        yield return DeleteAreaButton;
        yield return OverviewButton;
        yield return RestoreButton;
        yield return AlwaysOnTopButton;
        yield return SettingsButton;
        yield return ClearDeleteHistoryButton;
        yield return MinimizeButton;
        yield return CloseButton;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindow.ConfigureResizableFrame(this);
    }

    protected override void OnClosed(EventArgs e)
    {
        CommitTextEdit();
        PatternSettingsStore.Save(_viewState.GridSpacing, _viewState.GridOpacity);
        CloseTabDragPreview();
        CloseExternalDragPreview();
        _session.Canvases.CollectionChanged -= Canvases_OnChanged;
        _session.CanvasChanged -= Session_OnCanvasChanged;
        _session.DeleteHistoryChanged -= Session_OnDeleteHistoryChanged;
        base.OnClosed(e);
    }

    private void Canvases_OnChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_session.FindCanvas(_viewState.ActiveCanvasId) is null && _session.Canvases.Count > 0)
            {
                var fallbackIndex = CanvasNavigationMath.FindFallbackIndex(
                    e.OldStartingIndex,
                    _session.Canvases.Count);
                if (fallbackIndex >= 0)
                {
                    _viewState.ActivateCanvas(_session.Canvases[fallbackIndex].Id);
                    _viewState.ClearSelection();
                    RefreshCanvasItems();
                }
            }

            RefreshCanvasTabs();
            UpdateReadouts();
        }));
    }

    private void Session_OnCanvasChanged(object? sender, CanvasChangedEventArgs e)
    {
        if (e.CanvasId != _viewState.ActiveCanvasId)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.CanvasId != _viewState.ActiveCanvasId)
            {
                return;
            }

            if (_editingItemId is null)
            {
                RefreshCanvasItems();
            }
            else
            {
                RefreshItemVisuals();
            }
        }));
    }

    private void Session_OnDeleteHistoryChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(UpdateReadouts));
    }

    private void RefreshCanvasTabs()
    {
        if (CanvasTabsHost is null)
        {
            return;
        }

        CanvasTabsHost.Children.Clear();
        for (var index = 0; index < _session.Canvases.Count; index++)
        {
            var canvas = _session.Canvases[index];
            var isActive = canvas.Id == _viewState.ActiveCanvasId;
            var button = new Button
            {
                Content = SvgIconProvider.CreateIcon(
                    isActive ? "tabactived.svg" : "tabdefault.svg",
                    19),
                Tag = canvas.Id,
                ToolTip = canvas.Title,
                Style = (Style)FindResource("TabHitTarget"),
                Width = 40,
                Height = 40,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand
            };
            button.Click += CanvasTabButton_OnClick;
            button.PreviewMouseLeftButtonDown += CanvasTabButton_OnPreviewMouseLeftButtonDown;
            button.PreviewMouseMove += CanvasTabButton_OnPreviewMouseMove;
            button.PreviewMouseLeftButtonUp += CanvasTabButton_OnPreviewMouseLeftButtonUp;
            CanvasTabsHost.Children.Add(button);
        }
    }

    private void InitializeIconVisuals()
    {
        SvgIconProvider.Preload(
            "close.svg",
            "deletearea.svg",
            "minimize.svg",
            "overview.svg",
            "pin.svg",
            "pinned.svg",
            "settings.svg",
            "tabactived.svg",
            "tabadd.svg",
            "tabdefault.svg",
            "undo.svg");
        SvgIconProvider.Apply(NewCanvasButton, "tabadd.svg", 18);
        SvgIconProvider.Apply(OverviewButton, "overview.svg", 18);
        SvgIconProvider.Apply(RestoreButton, "undo.svg", 18);
        SvgIconProvider.Apply(SettingsButton, "settings.svg", 19);
        SvgIconProvider.Apply(MinimizeButton, "minimize.svg", 18);
        SvgIconProvider.Apply(CloseButton, "close.svg", 18);
        ApplyDeleteAreaIcon(active: false);
        SvgIconProvider.Apply(AlwaysOnTopGlyph, _viewState.AlwaysOnTop ? "pinned.svg" : "pin.svg", 20);
        SvgIconProvider.Apply(ClearDeleteHistoryButton, "deletearea.svg", 18);
    }

    private static void EnsureDemoItems(CanvasModel? canvas)
    {
        if (canvas is null || canvas.Items.Count > 0)
        {
            return;
        }

        canvas.Items.Add(new TextItemModel(
            "Canvas placeholder\nDrag items, Ctrl+click to multi-select, and resize from any border edge.",
            new WorldPoint(52, 177),
            new WorldSize(330, 188))
        {
            ZIndex = 1
        });
    }

    private void RefreshCanvasItems()
    {
        if (CanvasSurface is null)
        {
            return;
        }

        CommitTextEdit();

        CanvasSurface.Children.Clear();
        _itemElements.Clear();
        _itemVisualSurfaces.Clear();
        _itemCaptions.Clear();
        _itemCaptionUnderlines.Clear();
        MarqueeLayer.Children.Clear();

        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            _viewState.ClearSelection();
            return;
        }

        var liveItemIds = canvas.Items.Select(item => item.Id).ToHashSet();
        if (_viewState.SelectedItemIds.Any(itemId => !liveItemIds.Contains(itemId)))
        {
            _viewState.SetSelection(_viewState.SelectedItemIds.Where(liveItemIds.Contains));
        }

        foreach (var item in canvas.Items.OrderBy(item => item.ZIndex))
        {
            var element = CreateItemElement(item);
            _itemElements[item.Id] = element;
            CanvasSurface.Children.Add(element);
        }

    }

    private Border CreateItemElement(ItemModel item)
    {
        var element = new Border
        {
            Tag = item.Id,
            Width = item.Size.Width,
            Height = item.Size.Height,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            Padding = new Thickness(0),
            Cursor = Cursors.Hand,
            SnapsToDevicePixels = true
        };
        Border? visualSurface = null;

        switch (item)
        {
            case TextItemModel text:
                element.Padding = new Thickness(18, 18, 6, 18);
                element.Background = new SolidColorBrush(Color.FromArgb(246, 25, 25, 27));
                element.BorderBrush = new SolidColorBrush(Color.FromArgb(205, 71, 80, 87));
                element.BorderThickness = new Thickness(1);
                element.CornerRadius = new CornerRadius(12);
                element.Child = MarkdownPreviewRenderer.CreatePreview(text.MarkdownSource);
                visualSurface = element;
                break;

            case ImageItemModel image:
                var imagePreview = CreateImageItemPreview(image);
                visualSurface = imagePreview.VisualSurface;
                element.Child = imagePreview.Element;
                break;

            case FileItemModel file:
                var filePreview = CreateFileItemPreview(file);
                visualSurface = filePreview.VisualSurface;
                element.Child = filePreview.Element;
                break;

            case GenericItemModel generic:
                visualSurface = new Border
                {
                    Background = Brushes.Transparent,
                    BorderBrush = GetDefaultItemBorderBrush(generic),
                    BorderThickness = new Thickness(0.8),
                    Padding = new Thickness(12),
                    Child = new TextBlock
                    {
                        Text = generic.Description,
                        Foreground = new SolidColorBrush(Color.FromRgb(177, 166, 172)),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 12
                    }
                };
                element.Child = visualSurface;
                break;
        }

        if (visualSurface is not null)
        {
            _itemVisualSurfaces[item.Id] = visualSurface;
        }

        Canvas.SetLeft(element, item.Position.X);
        Canvas.SetTop(element, item.Position.Y);
        Panel.SetZIndex(element, item.ZIndex);
        UpdateItemAppearance(item, element);
        return element;
    }

    private ItemPreview CreateImageItemPreview(ImageItemModel item)
    {
        var content = new Grid
        {
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var mediaSurface = new Border
        {
            Tag = false,
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true
        };
        var bitmap = item.InMemoryResource is not null
            ? TryCreateBitmapSource(item.InMemoryResource)
            : item.Path is not null
                ? TryCreateBitmapSource(item.Path)
                : null;
        if (bitmap is not null)
        {
            var visibleBitmap = CropToVisibleBounds(bitmap);
            var displaySize = FitBitmapSize(
                visibleBitmap,
                Math.Max(32, item.Size.Width - ImagePreviewHorizontalPadding),
                Math.Max(32, item.Size.Height - ImagePreviewVerticalPadding),
                allowUpscale: true);
            mediaSurface.Child = new Image
            {
                Source = visibleBitmap,
                Width = displaySize.Width,
                Height = displaySize.Height,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true
            };
        }
        else if (item.Path is not null && ShellIconProvider.TryGetIcon(item.Path) is BitmapSource shellIcon)
        {
            mediaSurface.Tag = true;
            var visibleIcon = CropToVisibleBounds(shellIcon);
            var iconLimit = GetFileIconDisplayLimit(item);
            var displaySize = FitBitmapSize(
                visibleIcon,
                Math.Min(Math.Max(32, item.Size.Width - 16), iconLimit),
                Math.Min(Math.Max(32, item.Size.Height - 40), iconLimit),
                allowUpscale: true);
            mediaSurface.Child = new Image
            {
                Source = visibleIcon,
                Width = displaySize.Width,
                Height = displaySize.Height,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.92
            };
        }
        else
        {
            mediaSurface.Child = CreateFallbackMediaIcon(GetFallbackIconSize(item, 44));
        }

        content.Children.Add(mediaSurface);

        var caption = CreateItemCaption(
            item.Path is null ? "Pasted image" : GetSafeFileName(item.Path),
            item.Path,
            GetItemCaptionFontSize(item));
        Grid.SetRow(caption, 1);
        content.Children.Add(caption);
        _itemCaptions[item.Id] = caption;

        var underline = CreateItemCaptionUnderline(item, mediaSurface);
        Grid.SetRow(underline, 2);
        content.Children.Add(underline);
        _itemCaptionUnderlines[item.Id] = underline;

        return new ItemPreview(
            new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Child = content
            },
            mediaSurface);
    }

    private ItemPreview CreateFileItemPreview(FileItemModel item)
    {
        var content = new Grid
        {
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var iconSurface = new Border
        {
            Tag = true,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true
        };

        var icon = ShellIconProvider.TryGetIcon(item.Path);
        if (icon is not null)
        {
            var visibleIcon = CropToVisibleBounds(icon);
            var iconLimit = GetFileIconDisplayLimit(item);
            var displaySize = FitBitmapSize(
                visibleIcon,
                Math.Min(Math.Max(32, item.Size.Width - 16), iconLimit),
                Math.Min(Math.Max(32, item.Size.Height - 40), iconLimit),
                allowUpscale: true);
            iconSurface.Child = new Image
            {
                Source = visibleIcon,
                Width = displaySize.Width,
                Height = displaySize.Height,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                SnapsToDevicePixels = true
            };
        }
        else
        {
            iconSurface.Child = CreateFallbackFileIcon(GetFallbackIconSize(item, 46));
        }

        content.Children.Add(iconSurface);

        var caption = CreateItemCaption(
            GetSafeFileName(item.Path),
            item.Path,
            GetItemCaptionFontSize(item));
        Grid.SetRow(caption, 1);
        content.Children.Add(caption);
        _itemCaptions[item.Id] = caption;

        var underline = CreateItemCaptionUnderline(item, iconSurface);
        Grid.SetRow(underline, 2);
        content.Children.Add(underline);
        _itemCaptionUnderlines[item.Id] = underline;

        return new ItemPreview(
            new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Child = content
            },
            iconSurface);
    }

    private static Size FitBitmapSize(
        BitmapSource bitmap,
        double maxWidth,
        double maxHeight,
        bool allowUpscale = false)
    {
        if (bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0)
        {
            return new Size(1, 1);
        }

        var scale = Math.Min(
            maxWidth / bitmap.PixelWidth,
            maxHeight / bitmap.PixelHeight);
        if (!allowUpscale)
        {
            scale = Math.Min(1, scale);
        }

        scale = Math.Max(0.01, scale);
        return new Size(
            Math.Max(1, bitmap.PixelWidth * scale),
            Math.Max(1, bitmap.PixelHeight * scale));
    }

    private static BitmapSource CropToVisibleBounds(BitmapSource bitmap)
    {
        if ((long)bitmap.PixelWidth * bitmap.PixelHeight > 16_000_000)
        {
            return bitmap;
        }

        try
        {
            var converted = new FormatConvertedBitmap(
                bitmap,
                PixelFormats.Bgra32,
                null,
                0);
            var width = converted.PixelWidth;
            var height = converted.PixelHeight;
            var stride = width * 4;
            var pixels = new byte[stride * height];
            converted.CopyPixels(pixels, stride, 0);

            var left = width;
            var top = height;
            var right = -1;
            var bottom = -1;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (pixels[y * stride + x * 4 + 3] < 12)
                    {
                        continue;
                    }

                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }

            if (right < left || bottom < top ||
                (left == 0 && top == 0 && right == width - 1 && bottom == height - 1))
            {
                return bitmap;
            }

            var cropped = new CroppedBitmap(
                converted,
                new Int32Rect(left, top, right - left + 1, bottom - top + 1));
            cropped.Freeze();
            return cropped;
        }
        catch (ArgumentException)
        {
            return bitmap;
        }
        catch (InvalidOperationException)
        {
            return bitmap;
        }
        catch (OutOfMemoryException)
        {
            return bitmap;
        }
    }

    private static TextBlock CreateItemCaption(string text, string? path, double fontSize)
    {
        return new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(text) ? "Untitled" : text,
            ToolTip = path,
            Foreground = new SolidColorBrush(ItemCaptionRestColor),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = fontSize,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(8, 3, 8, 3)
        };
    }

    private static Border CreateItemCaptionUnderline(ItemModel item, Border visualSurface)
    {
        return new Border
        {
            Width = Math.Max(6, GetVisualSurfaceWidth(visualSurface, item) / 5),
            Height = 1.5,
            Background = new SolidColorBrush(ItemCaptionUnderlineColor),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 0, 5),
            Opacity = 0,
            IsHitTestVisible = false
        };
    }

    private static double GetVisualSurfaceWidth(Border visualSurface, ItemModel item)
    {
        if (visualSurface.Child is FrameworkElement child && child.Width > 0)
        {
            return child.Width;
        }

        if (visualSurface.ActualWidth > 0)
        {
            return visualSurface.ActualWidth;
        }

        return item.Size.Width;
    }

    private static double GetItemCaptionFontSize(ItemModel item)
    {
        return Math.Clamp(11 * item.Size.Width / 240, 8, 18);
    }

    private static double GetFileIconDisplayLimit(ItemModel item)
    {
        var widthScale = item.Size.Width / 240;
        var contentHeight = Math.Max(24, item.Size.Height - 40);
        var heightScale = contentHeight / 88;
        return Math.Clamp(
            DefaultVisibleFileIconUnit * Math.Min(widthScale, heightScale),
            28,
            180);
    }

    private static double GetFallbackIconSize(ItemModel item, double baseSize)
    {
        var widthScale = Math.Max(0.5, item.Size.Width / 240);
        var contentHeight = Math.Max(24, item.Size.Height - 40);
        return Math.Max(24, Math.Min(baseSize * widthScale, contentHeight));
    }

    private static FrameworkElement CreateFallbackMediaIcon(double size)
    {
        return CreateFallbackOutlineIcon(
            "M4,5 L20,5 L20,19 L4,19 Z M7,16 L10,12 L13,15 L16,11 L20,16 M15,9 A2,2 0 1,0 15,5 A2,2 0 1,0 15,9",
            size);
    }

    private static FrameworkElement CreateFallbackFileIcon(double size)
    {
        return CreateFallbackOutlineIcon(
            "M5,3 L14,3 L19,8 L19,21 L5,21 Z M14,3 L14,8 L19,8 M8,12 L16,12 M8,16 L16,16",
            size);
    }

    private static FrameworkElement CreateFallbackOutlineIcon(string data, double size)
    {
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Fill = Brushes.Transparent,
            Stroke = new SolidColorBrush(Color.FromArgb(185, 177, 166, 172)),
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return icon;
    }

    private static TextBox CreateTextEditor(TextItemModel item)
    {
        return new TextBox
        {
            Text = item.MarkdownSource,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.FromRgb(184, 171, 175)),
            CaretBrush = new SolidColorBrush(Color.FromRgb(224, 212, 216)),
            FontSize = 13,
            UndoLimit = 100,
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
    }

    private void RefreshItemVisuals()
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        // Selection/hover changes adjust the TextItem border. That can cause
        // WPF's internal ScrollViewer to remeasure and reset its offset. Keep
        // the relative position across that visual refresh so a normal click
        // never jumps a long TextItem back to its first line.
        var textScrollRatios = CaptureTextScrollRatios(canvas.Items);

        foreach (var item in canvas.Items)
        {
            if (!_itemElements.TryGetValue(item.Id, out var element))
            {
                continue;
            }

            element.Width = item.Size.Width;
            element.Height = item.Size.Height;
            Panel.SetZIndex(element, item.ZIndex);
            Canvas.SetLeft(element, item.Position.X);
            Canvas.SetTop(element, item.Position.Y);
            if (_itemCaptions.TryGetValue(item.Id, out var caption))
            {
                caption.FontSize = GetItemCaptionFontSize(item);
            }
            if (item is not TextItemModel &&
                _itemVisualSurfaces.TryGetValue(item.Id, out var visualSurface))
            {
                UpdateNonTextVisualSize(item, visualSurface);
            }
            if (_itemCaptionUnderlines.TryGetValue(item.Id, out var underline))
            {
                var iconWidth = _itemVisualSurfaces.TryGetValue(item.Id, out var underlineSurface)
                    ? GetVisualSurfaceWidth(underlineSurface, item)
                    : item.Size.Width;
                underline.Width = Math.Max(6, iconWidth / 5);
            }

            UpdateItemAppearance(item, element);
        }

        ScheduleTextScrollRestores(textScrollRatios);
    }

    private Dictionary<Guid, double> CaptureTextScrollRatios(IEnumerable<ItemModel> items)
    {
        var ratios = new Dictionary<Guid, double>();
        foreach (var textItem in items.OfType<TextItemModel>())
        {
            if (_itemElements.TryGetValue(textItem.Id, out var textElement) &&
                TryGetVerticalScrollRatio(textElement.Child) is double ratio)
            {
                ratios[textItem.Id] = ratio;
            }
        }

        return ratios;
    }

    private static void UpdateNonTextVisualSize(ItemModel item, Border visualSurface)
    {
        var maxWidth = Math.Max(32, item.Size.Width - 16);
        var maxHeight = Math.Max(32, item.Size.Height - 40);
        var isCompactIcon = visualSurface.Tag is true;

        if (visualSurface.Child is Image image && image.Source is BitmapSource bitmap)
        {
            var iconLimit = GetFileIconDisplayLimit(item);
            var displaySize = FitBitmapSize(
                bitmap,
                item is ImageItemModel
                    ? maxWidth
                    : isCompactIcon
                        ? Math.Min(maxWidth, iconLimit)
                        : maxWidth,
                item is ImageItemModel
                    ? maxHeight
                    : isCompactIcon
                        ? Math.Min(maxHeight, iconLimit)
                        : maxHeight,
                allowUpscale: true);
            image.Width = displaySize.Width;
            image.Height = displaySize.Height;
            return;
        }

        if (visualSurface.Child is FrameworkElement fallback)
        {
            var fallbackSize = item is FileItemModel
                ? GetFallbackIconSize(item, 46)
                : GetFallbackIconSize(item, 44);
            fallback.Width = fallbackSize;
            fallback.Height = fallbackSize;
        }
    }

    private void UpdateItemAppearance(ItemModel item, Border element)
    {
        var visualSurface = _itemVisualSurfaces.TryGetValue(item.Id, out var surface)
            ? surface
            : element;

        if (item is TextItemModel)
        {
            if (_viewState.IsItemSelected(item.Id))
            {
                visualSurface.BorderBrush = new SolidColorBrush(Color.FromArgb(210, 174, 164, 169));
                visualSurface.BorderThickness = new Thickness(2.15);
            }
            else if (_viewState.HoveredItemId == item.Id)
            {
                visualSurface.BorderBrush = new SolidColorBrush(Color.FromArgb(145, 139, 147, 150));
                visualSurface.BorderThickness = new Thickness(1.15);
            }
            else
            {
                visualSurface.BorderBrush = GetDefaultItemBorderBrush(item);
                visualSurface.BorderThickness = new Thickness(0.8);
            }
        }
        else
        {
            var isExternalDragArmed = _externalDragArmedItemIds.Contains(item.Id);
            visualSurface.BorderBrush = isExternalDragArmed
                ? new SolidColorBrush(ExternalDragArmedColor)
                : Brushes.Transparent;
            visualSurface.BorderThickness = isExternalDragArmed
                ? new Thickness(2.4)
                : new Thickness(0);

            var isSelected = _viewState.IsItemSelected(item.Id);
            var isHovered = _viewState.HoveredItemId == item.Id;
            var captionBrush = isSelected || isHovered
                ? new SolidColorBrush(ItemCaptionActiveColor)
                : new SolidColorBrush(ItemCaptionRestColor);
            if (_itemCaptions.TryGetValue(item.Id, out var caption))
            {
                caption.Foreground = captionBrush;
            }

            if (_itemCaptionUnderlines.TryGetValue(item.Id, out var underline))
            {
                underline.Background = new SolidColorBrush(ItemCaptionUnderlineColor);
                underline.Opacity = isSelected ? 1 : 0;
            }

            if (item is GenericItemModel && visualSurface.Child is TextBlock description)
            {
                description.Foreground = captionBrush;
            }
        }

        if (!ReferenceEquals(visualSurface, element))
        {
            element.BorderBrush = Brushes.Transparent;
            element.BorderThickness = new Thickness(0);
            element.Background = Brushes.Transparent;
        }
    }

    private static Brush GetDefaultItemBorderBrush(ItemModel item)
    {
        return item switch
        {
            TextItemModel => new SolidColorBrush(Color.FromArgb(170, 73, 78, 82)),
            ImageItemModel => new SolidColorBrush(Color.FromArgb(145, 84, 91, 94)),
            FileItemModel => new SolidColorBrush(Color.FromArgb(140, 80, 88, 91)),
            _ => new SolidColorBrush(Color.FromArgb(135, 91, 84, 94))
        };
    }

    private void CanvasTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_suppressNextTabClick)
        {
            _suppressNextTabClick = false;
            e.Handled = true;
            return;
        }

        if (sender is Button { Tag: Guid canvasId })
        {
            ActivateCanvasTab(canvasId);
        }
    }

    private void ActivateCanvasTab(Guid canvasId)
    {
        if (_session.FindCanvas(canvasId) is null)
        {
            return;
        }

        ResetPasteChain();
        CommitTextEdit();
        _viewState.ActivateCanvas(canvasId);
        _viewState.ClearSelection();
        RefreshCanvasItems();
        RefreshCanvasTabs();
        UpdateReadouts();
    }

    private void CanvasTabButton_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button { Tag: Guid canvasId })
        {
            return;
        }

        _tabDragCanvasId = canvasId;
        CloseTabDragPreview();
        _tabDragSourceActive = canvasId == _viewState.ActiveCanvasId;
        _tabDragButton = sender as Button;
        _tabDragStartPointer = e.GetPosition(this);
        _tabDragAnchorOffset = _tabDragStartPointer;
        _tabDragMoved = false;
        _suppressNextTabClick = false;
        UpdateDeleteAreaDropTarget(false);
        if (sender is Button button)
        {
            button.CaptureMouse();
        }
    }

    private void CanvasTabButton_OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_tabDragCanvasId is not Guid canvasId || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var delta = e.GetPosition(this) - _tabDragStartPointer;
        if (delta.Length < TabDragThreshold)
        {
            return;
        }

        if (!_tabDragMoved)
        {
            _tabDragMoved = true;
            if (_tabDragButton is not null)
            {
                _tabDragButton.Opacity = 0.38;
            }
            BeginTabDragPreview(canvasId);
        }

        UpdateDeleteAreaDropTarget(IsPointerInside(DeleteAreaButton));
        UpdateTabDragPreviewPosition();
        UpdateTabDragPreviewVisual();
    }

    private void CanvasTabButton_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_tabDragCanvasId is not Guid canvasId)
        {
            return;
        }

        var wasDragged = _tabDragMoved;
        var droppedOnDeleteArea = _deleteAreaDropTargetActive || IsPointerInside(DeleteAreaButton);
        var droppedOutsideWindow = !IsPointerInsideWindow();
        var releasePoint = NativeWindow.GetCursorScreenPoint(this);
        var tabAnchorOffset = _tabDragAnchorOffset;

        if (sender is Button button && button.IsMouseCaptured)
        {
            button.ReleaseMouseCapture();
        }

        _tabDragCanvasId = null;
        _tabDragSourceActive = false;
        _tabDragMoved = false;
        CloseTabDragPreview();
        UpdateDeleteAreaDropTarget(false);

        if (wasDragged && droppedOnDeleteArea)
        {
            _suppressNextTabClick = true;
            CommitTextEdit();
            if (_session.FindCanvas(canvasId) is CanvasModel canvas &&
                _session.DeleteCanvas(canvas) is not null)
            {
                _viewState.ClearSelection();
            }

            e.Handled = true;
            return;
        }

        if (wasDragged && droppedOutsideWindow && _tearOutCanvas is not null)
        {
            _suppressNextTabClick = true;
            if (_session.FindCanvas(canvasId) is CanvasModel canvas)
            {
                _tearOutCanvas(canvas, releasePoint, tabAnchorOffset);
            }

            e.Handled = true;
            return;
        }

        if (wasDragged)
        {
            _suppressNextTabClick = true;
            e.Handled = true;
            return;
        }

        if (!wasDragged)
        {
            _suppressNextTabClick = true;
            ActivateCanvasTab(canvasId);
            e.Handled = true;
        }
    }

    private void BeginTabDragPreview(Guid canvasId)
    {
        if (_session.FindCanvas(canvasId) is not CanvasModel)
        {
            return;
        }

        _tabDragPreviewCanvasId = canvasId;
        _tabDragPreviewSurface = new Border
        {
            Width = 42,
            Height = 42,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Child = SvgIconProvider.CreateIcon(
                _tabDragSourceActive ? "tabactived.svg" : "tabdefault.svg",
                24)
        };
        _tabDragPreviewWindow = new Window
        {
            Width = 42,
            Height = 42,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Focusable = false,
            IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = _tabDragPreviewSurface
        };
        _tabDragPreviewWindow.Show();
        UpdateTabDragPreviewVisual();
        UpdateTabDragPreviewPosition();
    }

    private void UpdateTabDragPreviewPosition()
    {
        if (_tabDragPreviewWindow is null)
        {
            return;
        }

        var cursor = NativeWindow.GetCursorScreenPoint(this);
        _tabDragPreviewWindow.Left = cursor.X - (_tabDragPreviewWindow.Width / 2);
        _tabDragPreviewWindow.Top = cursor.Y - (_tabDragPreviewWindow.Height / 2);
    }

    private void UpdateTabDragPreviewVisual()
    {
        if (_tabDragPreviewSurface is null || _tabDragPreviewCanvasId is not Guid canvasId)
        {
            return;
        }

        var isDeleteTarget = _deleteAreaDropTargetActive;
        _tabDragPreviewSurface.Background = isDeleteTarget
            ? new SolidColorBrush(Color.FromArgb(210, 187, 45, 61))
            : Brushes.Transparent;
        _tabDragPreviewSurface.BorderBrush = isDeleteTarget
            ? new SolidColorBrush(Color.FromRgb(255, 119, 132))
            : Brushes.Transparent;
        if (_tabDragPreviewSurface.Child is System.Windows.Shapes.Path icon)
        {
            var iconName = isDeleteTarget
                ? "deletearea.svg"
                : _tabDragSourceActive
                    ? "tabactived.svg"
                    : "tabdefault.svg";
            SvgIconProvider.Apply(
                icon,
                iconName,
                24);
            icon.Stroke = isDeleteTarget
                ? new SolidColorBrush(Color.FromRgb(255, 224, 226))
                : new SolidColorBrush(Color.FromArgb(245, 238, 244, 247));
        }
    }

    private void CloseTabDragPreview()
    {
        if (_tabDragButton is not null)
        {
            _tabDragButton.Opacity = 1;
            _tabDragButton = null;
        }

        var previewWindow = _tabDragPreviewWindow;
        _tabDragPreviewWindow = null;
        _tabDragPreviewSurface = null;
        _tabDragPreviewCanvasId = null;
        _tabDragSourceActive = false;
        if (previewWindow is not null)
        {
            previewWindow.Close();
        }
    }

    private void NewCanvasButton_OnClick(object sender, RoutedEventArgs e)
    {
        ResetPasteChain();
        CommitTextEdit();
        var canvas = _session.CreateCanvas();
        _viewState.ActivateCanvas(canvas.Id);
        _viewState.ClearSelection();
        RefreshCanvasItems();
        RefreshCanvasTabs();
        UpdateReadouts();
    }

    private void MinimizeButton_OnClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaximizeButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Close();

    private void Window_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        ClearExternalDragArmedItemsIfOutside(source, e.GetPosition(ViewportHost));

        if (!_settingsOpen)
        {
            return;
        }

        if (IsDescendantOf(source, SettingsBubble) ||
            IsDescendantOf(source, SettingsButton))
        {
            return;
        }

        _settingsOpen = false;
        AnimateSettingsBubble(false);
    }

    private void Window_OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        ClearExternalDragArmedItemsIfOutside(
            e.OriginalSource as DependencyObject,
            e.GetPosition(ViewportHost));
    }

    private void Window_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IsTextEditorTarget(e.OriginalSource as DependencyObject))
        {
            return;
        }

        var modifiers = Keyboard.Modifiers;
        if (e.Key == Key.V && modifiers == ModifierKeys.Control)
        {
            PasteFromClipboard();
            e.Handled = true;
        }
        else if (e.Key == Key.C && modifiers == ModifierKeys.Control)
        {
            CopySelectionToClipboard();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && modifiers == ModifierKeys.None)
        {
            DeleteSelectedItems();
            e.Handled = true;
        }
    }

    private void PasteFromClipboard(Point? viewPoint = null)
    {
        IDataObject? data;
        try
        {
            data = Clipboard.GetDataObject();
        }
        catch (ExternalException)
        {
            return;
        }

        if (data is null)
        {
            return;
        }

        var drafts = ReadExternalItems(data);
        if (drafts.Count == 0)
        {
            return;
        }

        var anchor = ToWorldPoint(viewPoint ?? GetPasteViewPoint());
        var fingerprint = CreatePasteFingerprint(drafts);
        var isRepeat = _lastPasteCanvasId == _viewState.ActiveCanvasId &&
                       _lastPasteAnchor is WorldPoint previousAnchor &&
                       Distance(previousAnchor, anchor) <= PasteAnchorResetDistance &&
                       string.Equals(_lastPasteFingerprint, fingerprint, StringComparison.Ordinal);
        var repeatIndex = isRepeat ? _pasteRepeatIndex + 1 : 0;
        CreateExternalItems(drafts, anchor, repeatIndex);
        _lastPasteCanvasId = _viewState.ActiveCanvasId;
        _lastPasteAnchor = anchor;
        _lastPasteFingerprint = fingerprint;
        _pasteRepeatIndex = repeatIndex;
    }

    private void CopySelectionToClipboard()
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        var selectedItems = canvas?.Items
            .Where(item => _viewState.IsItemSelected(item.Id))
            .OrderBy(item => item.ZIndex)
            .ToList() ?? new List<ItemModel>();
        var data = CreateItemDataObject(selectedItems);
        if (data is null)
        {
            return;
        }

        try
        {
            Clipboard.SetDataObject(data, true);
            ResetPasteChain();
        }
        catch (ExternalException)
        {
        }
    }

    private DataObject? CreateItemDataObject(
        IReadOnlyList<ItemModel> selectedItems,
        bool forExternalDrag = false)
    {
        if (selectedItems.Count == 0)
        {
            return null;
        }

        var data = new DataObject();
        var textParts = new List<string>();
        var paths = new StringCollection();
        BitmapSource? bitmap = null;

        foreach (var item in selectedItems)
        {
            switch (item)
            {
                case TextItemModel text:
                    textParts.Add(text.MarkdownSource);
                    break;
                case ImageItemModel image when image.InMemoryResource is not null:
                    var memoryBitmap = TryCreateBitmapSource(image.InMemoryResource);
                    bitmap ??= memoryBitmap;
                    if (image.Path is not null)
                    {
                        paths.Add(image.Path);
                    }
                    else if (forExternalDrag && memoryBitmap is not null)
                    {
                        var temporaryPath = ExternalDragTempStore.TryCreatePng(memoryBitmap);
                        if (temporaryPath is not null)
                        {
                            paths.Add(temporaryPath);
                        }
                    }

                    break;
                case ImageItemModel image when image.Path is not null:
                    paths.Add(image.Path);
                    break;
                case FileItemModel file:
                    paths.Add(file.Path);
                    break;
                case GenericItemModel generic:
                    textParts.Add(generic.Description);
                    break;
            }
        }

        if (textParts.Count > 0)
        {
            data.SetText(string.Join(Environment.NewLine + Environment.NewLine, textParts), TextDataFormat.UnicodeText);
        }

        if (paths.Count > 0)
        {
            data.SetFileDropList(paths);
        }

        if (bitmap is not null)
        {
            data.SetData(DataFormats.Bitmap, bitmap);
        }

        if (forExternalDrag)
        {
            data.SetData(InternalExternalDragFormat, true);
        }

        if (textParts.Count == 0 && paths.Count == 0 && bitmap is null)
        {
            return null;
        }

        return data;
    }

    private void CreateExternalItems(
        IReadOnlyList<ExternalItemDraft> drafts,
        WorldPoint anchor,
        int repeatIndex)
    {
        CommitTextEdit();
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        var sizes = drafts.Select(GetExternalItemSize).ToArray();
        var positions = PastePlacementMath.ArrangeBatch(anchor, sizes, repeatIndex);
        var nextZIndex = canvas.Items.Count == 0
            ? 0
            : canvas.Items.Min(item => item.ZIndex) - drafts.Count;
        var createdIds = new List<Guid>(drafts.Count);

        for (var index = 0; index < drafts.Count; index++)
        {
            var draft = drafts[index];
            var item = CreateItemFromDraft(draft, positions[index], sizes[index]);
            item.ZIndex = nextZIndex++;
            canvas.Items.Add(item);
            createdIds.Add(item.Id);
        }

        _viewState.SetSelection(createdIds);
        RefreshCanvasItems();
    }

    private static WorldSize GetExternalItemSize(ExternalItemDraft draft)
    {
        if (draft.Kind == ItemKind.Image)
        {
            var bitmap = draft.ImageResource is not null
                ? TryCreateBitmapSource(draft.ImageResource)
                : draft.Path is not null
                    ? TryCreateBitmapSource(draft.Path)
                    : null;
            if (bitmap is not null)
            {
                return GetImageItemSize(bitmap);
            }
        }

        return draft.Kind switch
        {
            ItemKind.Text => new WorldSize(280, 100),
            ItemKind.Image => new WorldSize(
                ImagePreviewUnit + ImagePreviewHorizontalPadding,
                ImagePreviewUnit + ImagePreviewVerticalPadding),
            ItemKind.File => new WorldSize(240, 128),
            _ => new WorldSize(260, 100)
        };
    }

    private static WorldSize GetImageItemSize(BitmapSource bitmap)
    {
        var visibleBitmap = CropToVisibleBounds(bitmap);
        var pixelWidth = Math.Max(1, visibleBitmap.PixelWidth);
        var pixelHeight = Math.Max(1, visibleBitmap.PixelHeight);
        var longSide = Math.Max(pixelWidth, pixelHeight);
        var clampedResolution = Math.Clamp(
            (double)longSide,
            MinImageResolution,
            MaxImageResolution);
        var resolutionProgress = (clampedResolution - MinImageResolution) /
                                 (MaxImageResolution - MinImageResolution);
        var previewScale = MinImagePreviewScale +
                           ((MaxImagePreviewScale - MinImagePreviewScale) * resolutionProgress);
        // The mapped square is only a reference for the longest edge. The
        // actual ImageItem surface remains the source image's rectangle.
        var targetLongSide = ImagePreviewUnit * previewScale;
        var imageScale = targetLongSide / longSide;
        var previewWidth = pixelWidth * imageScale;
        var previewHeight = pixelHeight * imageScale;

        return new WorldSize(
            previewWidth + ImagePreviewHorizontalPadding,
            previewHeight + ImagePreviewVerticalPadding);
    }

    private static ItemModel CreateItemFromDraft(ExternalItemDraft draft, WorldPoint position, WorldSize size)
    {
        return draft.Kind switch
        {
            ItemKind.Text => new TextItemModel(draft.Text ?? string.Empty, position, size),
            ItemKind.Image => new ImageItemModel(draft.Path, position, size, draft.ImageResource),
            ItemKind.File => new FileItemModel(draft.Path ?? string.Empty, position, size),
            _ => new GenericItemModel(draft.Description, position, size)
        };
    }

    private static IReadOnlyList<ExternalItemDraft> ReadExternalItems(IDataObject data)
    {
        try
        {
            var imageResource = TryReadClipboardImage(data);
            if (imageResource is not null)
            {
                return new[]
                {
                    new ExternalItemDraft(ItemKind.Image, null, null, imageResource, "Clipboard image")
                };
            }

            var paths = ReadFileDropPaths(data);
            if (paths.Count > 0)
            {
                return paths
                    .Select(path => IsImagePath(path)
                        ? new ExternalItemDraft(ItemKind.Image, null, path, null, "Image file")
                        : new ExternalItemDraft(ItemKind.File, null, path, null, "File"))
                    .ToArray();
            }

            var text = ReadClipboardText(data);
            if (!string.IsNullOrEmpty(text))
            {
                return new[]
                {
                    new ExternalItemDraft(ItemKind.Text, text, null, null, "Clipboard text")
                };
            }

            var formats = data.GetFormats();
            if (formats.Length == 0)
            {
                return Array.Empty<ExternalItemDraft>();
            }

            return new[]
            {
                new ExternalItemDraft(
                    ItemKind.Generic,
                    null,
                    null,
                    null,
                    $"Unsupported clipboard content\n{string.Join(", ", formats.Take(4))}")
            };
        }
        catch (ExternalException)
        {
            return Array.Empty<ExternalItemDraft>();
        }
        catch (InvalidOperationException)
        {
            return Array.Empty<ExternalItemDraft>();
        }
        catch (ArgumentException)
        {
            return Array.Empty<ExternalItemDraft>();
        }
    }

    private static InMemoryImageResource? TryReadClipboardImage(IDataObject data)
    {
        foreach (var format in new[] { DataFormats.Bitmap, DataFormats.Dib })
        {
            if (!data.GetDataPresent(format))
            {
                continue;
            }

            if (data.GetData(format) is not BitmapSource bitmap)
            {
                continue;
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            if (stream.Length > MaxClipboardImageBytes)
            {
                return null;
            }

            return new InMemoryImageResource(stream.ToArray(), bitmap.PixelWidth, bitmap.PixelHeight);
        }

        return null;
    }

    private static BitmapSource? TryCreateBitmapSource(InMemoryImageResource resource)
    {
        if (resource.PngData.Length == 0)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(resource.PngData, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static BitmapSource? TryCreateBitmapSource(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or InvalidOperationException or NotSupportedException or UriFormatException)
        {
            return null;
        }
    }

    private static List<string> ReadFileDropPaths(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
        {
            return new List<string>();
        }

        var raw = data.GetData(DataFormats.FileDrop);
        var paths = raw switch
        {
            string[] array => array,
            StringCollection collection => collection.Cast<string>().ToArray(),
            _ => Array.Empty<string>()
        };

        return paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToList();
    }

    private static string? ReadClipboardText(IDataObject data)
    {
        foreach (var format in new[] { DataFormats.UnicodeText, DataFormats.Text })
        {
            if (data.GetDataPresent(format) && data.GetData(format) is string text)
            {
                return text;
            }
        }

        return null;
    }

    private static bool IsImagePath(string path)
    {
        try
        {
            var extension = System.IO.Path.GetExtension(path);
            return extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".gif", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".tif", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string GetSafeFileName(string path)
    {
        try
        {
            var trimmedPath = path.TrimEnd(
                System.IO.Path.DirectorySeparatorChar,
                System.IO.Path.AltDirectorySeparatorChar);
            var name = System.IO.Path.GetFileName(trimmedPath);
            if (string.IsNullOrWhiteSpace(name) && Directory.Exists(path))
            {
                name = new DirectoryInfo(path).Name;
            }

            return string.IsNullOrWhiteSpace(name) ? path : name;
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    private static string CreatePasteFingerprint(IReadOnlyList<ExternalItemDraft> drafts)
    {
        return string.Join(
            "\u001f",
            drafts.Select(draft =>
                $"{draft.Kind}|{draft.Path}|{draft.Text}|{draft.ImageResource?.PixelWidth}|{draft.ImageResource?.PixelHeight}|{draft.ImageResource?.EstimatedBytes}|{draft.Description}"));
    }

    private Point GetPasteViewPoint()
    {
        if (ViewportHost.IsMouseOver && ViewportHost.ActualWidth > 0 && ViewportHost.ActualHeight > 0)
        {
            return Mouse.GetPosition(ViewportHost);
        }

        return new Point(
            Math.Max(0, ViewportHost.ActualWidth / 2),
            Math.Max(0, ViewportHost.ActualHeight / 2));
    }

    private WorldPoint ToWorldPoint(Point viewPoint)
    {
        return ViewportMath.ToWorld(
            new ViewPoint(viewPoint.X, viewPoint.Y),
            new ViewportState(_viewState.PanX, _viewState.PanY, _viewState.Zoom));
    }

    private static double Distance(WorldPoint first, WorldPoint second)
    {
        var deltaX = first.X - second.X;
        var deltaY = first.Y - second.Y;
        return Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
    }

    private void ResetPasteChain()
    {
        _lastPasteCanvasId = null;
        _lastPasteAnchor = null;
        _lastPasteFingerprint = null;
        _pasteRepeatIndex = 0;
    }

    private bool IsTextEditorTarget(DependencyObject? source)
    {
        return _editingTextBox is not null &&
               (IsInsideTextEditor(source) ||
                ReferenceEquals(Keyboard.FocusedElement, _editingTextBox));
    }

    private bool IsInsideTextEditor(DependencyObject? source)
    {
        return _editingTextBox is not null && IsDescendantOf(source, _editingTextBox);
    }

    private static bool IsInternalExternalDrag(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(InternalExternalDragFormat);
        }
        catch (ExternalException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool HasSupportedExternalData(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(DataFormats.Bitmap) ||
                   data.GetDataPresent(DataFormats.Dib) ||
                   data.GetDataPresent(DataFormats.FileDrop) ||
                   data.GetDataPresent(DataFormats.UnicodeText) ||
                   data.GetDataPresent(DataFormats.Text) ||
                   data.GetFormats().Length > 0;
        }
        catch (ExternalException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private bool CanPasteFromClipboard()
    {
        try
        {
            return Clipboard.GetDataObject() is IDataObject data && HasSupportedExternalData(data);
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    private void ShowCanvasContextMenu(Point pointer)
    {
        var contextMenu = new ContextMenu
        {
            PlacementTarget = ViewportHost,
            Placement = PlacementMode.MousePoint,
            StaysOpen = false
        };
        var pasteItem = new MenuItem
        {
            Header = "Paste",
            IsEnabled = CanPasteFromClipboard()
        };
        pasteItem.Click += (_, _) => PasteFromClipboard(pointer);
        contextMenu.Items.Add(pasteItem);
        contextMenu.IsOpen = true;
    }

    private void DeleteAreaButton_OnClick(object sender, RoutedEventArgs e)
    {
        DeleteSelectedItems();
    }

    private void DeleteAreaButton_OnMouseEnter(object sender, MouseEventArgs e)
    {
        _deleteAreaPointerOver = true;
        UpdateDeleteAreaVisual();
    }

    private void DeleteAreaButton_OnMouseLeave(object sender, MouseEventArgs e)
    {
        _deleteAreaPointerOver = false;
        UpdateDeleteAreaVisual();
    }

    private void UpdateDeleteAreaDropTarget(bool active)
    {
        if (_deleteAreaDropTargetActive == active)
        {
            return;
        }

        _deleteAreaDropTargetActive = active;
        UpdateDeleteAreaVisual();
    }

    private void UpdateDeleteAreaVisual()
    {
        if (DeleteAreaButton is null)
        {
            return;
        }

        var active = _deleteAreaPointerOver || _deleteAreaDropTargetActive;
        DeleteAreaButton.Tag = active;
        DeleteAreaButton.Background = active
            ? new SolidColorBrush(Color.FromArgb(224, 95, 57, 75))
            : Brushes.Transparent;
        DeleteAreaButton.BorderBrush = active
            ? new SolidColorBrush(Color.FromArgb(194, 140, 113, 129))
            : new SolidColorBrush(Color.FromArgb(112, 75, 85, 92));
        DeleteAreaButton.Foreground = active
            ? new SolidColorBrush(Color.FromRgb(239, 193, 201))
            : new SolidColorBrush(Color.FromRgb(184, 194, 198));
        ApplyDeleteAreaIcon(active);
    }

    private void ApplyDeleteAreaIcon(bool active)
    {
        SvgIconProvider.Apply(
            DeleteAreaButton,
            "deletearea.svg",
            20,
            active
                ? Color.FromRgb(239, 193, 201)
                : Color.FromRgb(184, 194, 198));
    }

    private bool IsPointerInside(FrameworkElement element)
    {
        var point = Mouse.GetPosition(element);
        return point.X >= 0 &&
               point.Y >= 0 &&
               point.X <= element.ActualWidth &&
               point.Y <= element.ActualHeight;
    }

    private bool IsPointerInsideWindow()
    {
        var point = NativeWindow.GetCursorScreenPoint(this);
        return point.X >= Left &&
               point.Y >= Top &&
               point.X <= Left + ActualWidth &&
               point.Y <= Top + ActualHeight;
    }

    private bool AreDraggedItemsOverDeleteArea()
    {
        if (_itemDragStartPositions.Count == 0)
        {
            return false;
        }

        try
        {
            var deleteAreaBounds = DeleteAreaButton
                .TransformToAncestor(RootSurface)
                .TransformBounds(new Rect(
                    0,
                    0,
                    Math.Max(1, DeleteAreaButton.ActualWidth),
                    Math.Max(1, DeleteAreaButton.ActualHeight)));

            var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
            if (canvas is null)
            {
                return false;
            }

            foreach (var item in canvas.Items)
            {
                if (!_itemDragStartPositions.ContainsKey(item.Id))
                {
                    continue;
                }

                if (!TryGetItemRenderedBounds(item, RootSurface, includeCaption: false, out var itemBounds))
                {
                    continue;
                }
                var intersection = Rect.Intersect(itemBounds, deleteAreaBounds);
                if (intersection.IsEmpty)
                {
                    continue;
                }

                var overlapArea = intersection.Width * intersection.Height;
                var itemArea = Math.Max(1, itemBounds.Width * itemBounds.Height);
                var deleteArea = Math.Max(1, deleteAreaBounds.Width * deleteAreaBounds.Height);
                if (overlapArea >= Math.Min(itemArea, deleteArea) * DeleteAreaOverlapRatio)
                {
                    return true;
                }
            }
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        return false;
    }

    private void DeleteSelectedItems(IEnumerable<Guid>? itemIds = null)
    {
        CommitTextEdit();
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        var ids = (itemIds ?? _viewState.SelectedItemIds).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        if (_session.DeleteItems(canvas, ids) is null)
        {
            return;
        }

        _viewState.ClearSelection();
        RefreshCanvasItems();
        UpdateReadouts();
    }

    private void OverviewButton_OnClick(object sender, RoutedEventArgs e)
    {
        ResetViewportToOverview();
    }

    private void OverviewButton_OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        ResetViewportToInitialZoomPreservingCenter();
        e.Handled = true;
    }

    private void RestoreButton_OnClick(object sender, RoutedEventArgs e)
    {
        var operation = _session.RestoreLatestDelete();
        if (operation is null)
        {
            return;
        }

        var restoredItemIds = operation.Items
            .Where(entry => entry.Canvas.Id == _viewState.ActiveCanvasId)
            .Select(entry => entry.Item.Id)
            .ToArray();
        if (restoredItemIds.Length > 0)
        {
            _viewState.SetSelection(restoredItemIds);
        }

        RefreshCanvasTabs();
        RefreshCanvasItems();
        UpdateReadouts();
    }

    private void ClearDeleteHistoryButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_session.DeleteHistory.Count == 0)
        {
            return;
        }

        _session.ClearDeleteHistory();
    }

    private void SettingsButton_OnClick(object sender, RoutedEventArgs e)
    {
        UpdateReadouts();
        _settingsOpen = !_settingsOpen;
        if (_settingsOpen)
        {
            SettingsBubble.Visibility = Visibility.Visible;
            SettingsBubble.Opacity = 0;
            SettingsBubbleScaleTransform.ScaleX = 0.92;
            SettingsBubbleScaleTransform.ScaleY = 0.92;
        }

        AnimateSettingsBubble(_settingsOpen);
    }

    private void AnimateSettingsBubble(bool open)
    {
        var duration = new Duration(TimeSpan.FromMilliseconds(180));
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var opacity = new DoubleAnimation
        {
            To = open ? 1 : 0,
            Duration = duration,
            EasingFunction = easing
        };
        if (!open)
        {
            opacity.Completed += (_, _) =>
            {
                if (!_settingsOpen)
                {
                    SettingsBubble.Visibility = Visibility.Collapsed;
                }
            };
        }

        SettingsBubble.BeginAnimation(UIElement.OpacityProperty, opacity);
        SettingsBubbleScaleTransform.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation
            {
                To = open ? 1 : 0.92,
                Duration = duration,
                EasingFunction = easing
            });
        SettingsBubbleScaleTransform.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation
            {
                To = open ? 1 : 0.92,
                Duration = duration,
                EasingFunction = easing
            });
    }

    private void GridSpacingSlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_viewInitialized || GridSpacingSlider is null || DotGridSurface is null)
        {
            return;
        }

        _viewState.GridSpacing = GridSpacingSlider.Value;
        ApplyGridSettings();
        PatternSettingsStore.Save(_viewState.GridSpacing, _viewState.GridOpacity);
    }

    private void PatternDotsButton_OnClick(object sender, RoutedEventArgs e)
    {
        SetGridPattern(GridPattern.Dots);
    }

    private void PatternLinesButton_OnClick(object sender, RoutedEventArgs e)
    {
        SetGridPattern(GridPattern.DiagonalLines);
    }

    private void SetGridPattern(GridPattern pattern)
    {
        if (!_viewInitialized || DotGridSurface is null)
        {
            return;
        }

        _viewState.GridPattern = pattern;
        UpdatePatternChoiceVisual();
        ApplyGridSettings();
    }

    private void UpdatePatternChoiceVisual()
    {
        if (PatternDotsButton is null || PatternLinesButton is null)
        {
            return;
        }

        PatternDotsButton.Tag = _viewState.GridPattern == GridPattern.Dots;
        PatternLinesButton.Tag = _viewState.GridPattern == GridPattern.DiagonalLines;
    }

    private void PatternOpacitySlider_OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_viewInitialized || PatternOpacitySlider is null || DotGridSurface is null)
        {
            return;
        }

        _viewState.GridOpacity = PatternOpacitySlider.Value;
        ApplyPatternOpacitySetting();
        PatternSettingsStore.Save(_viewState.GridSpacing, _viewState.GridOpacity);
    }

    private void ApplyGridSettings()
    {
        if (DotGridSurface is null)
        {
            return;
        }

        var spacingSetting = Math.Clamp(_viewState.GridSpacing, MinGridSpacing, MaxGridSpacing);
        var zoom = Math.Clamp(_viewState.Zoom, ViewportMath.MinZoom, ViewportMath.MaxZoom);
        var spacing = spacingSetting * zoom;
        _viewState.GridSpacing = spacingSetting;
        var pattern = _viewState.GridPattern switch
        {
            GridPattern.Dots => GridPattern.Dots,
            GridPattern.DiagonalLines => GridPattern.DiagonalLines,
            _ => GridPattern.Dots
        };
        _viewState.GridPattern = pattern;
        DotGridSurface.Visibility = Visibility.Visible;
        DotGridSurface.Background = CreateGridBrush(
            pattern,
            spacing,
            _viewState.PanX,
            _viewState.PanY);
        if (GridSpacingReadout is not null)
        {
            GridSpacingReadout.Text = $"Spacing: {spacingSetting:0} px";
        }
    }

    private static DrawingBrush CreateGridBrush(
        GridPattern pattern,
        double spacing,
        double panX,
        double panY)
    {
        var colorBrush = new SolidColorBrush(GridPatternColor);
        var drawingGroup = new DrawingGroup();

        switch (pattern)
        {
            case GridPattern.DiagonalLines:
                drawingGroup.Children.Add(
                    new GeometryDrawing(
                        null,
                        new Pen(colorBrush, GridPatternStrokeThickness),
                        new LineGeometry(new Point(0, spacing), new Point(spacing, 0))));
                break;
            default:
                drawingGroup.Children.Add(
                    new GeometryDrawing(
                        colorBrush,
                        null,
                        new EllipseGeometry(
                            new Point(2.5, 2.5),
                            GridPatternStrokeThickness,
                            GridPatternStrokeThickness)));
                break;
        }

        return new DrawingBrush
        {
            Drawing = drawingGroup,
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(panX, panY, spacing, spacing),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, spacing, spacing),
            Stretch = Stretch.None
        };
    }

    private void ApplyPatternOpacitySetting()
    {
        if (DotGridSurface is null)
        {
            return;
        }

        var opacity = Math.Clamp(_viewState.GridOpacity, 0, 1);
        _viewState.GridOpacity = opacity;
        DotGridSurface.Opacity = opacity;
        if (PatternOpacityReadout is not null)
        {
            PatternOpacityReadout.Text = $"Opacity: {opacity:P0}";
        }
    }

    private void UpdateAlwaysOnTopVisual()
    {
        if (AlwaysOnTopGlyph is null || AlwaysOnTopButton is null)
        {
            return;
        }

        SvgIconProvider.Apply(
            AlwaysOnTopGlyph,
            _viewState.AlwaysOnTop ? "pinned.svg" : "pin.svg",
            20);
        AlwaysOnTopGlyph.Opacity = _viewState.AlwaysOnTop ? 1 : 0.62;
        AlwaysOnTopButton.ToolTip = _viewState.AlwaysOnTop
            ? "Always on top: on"
            : "Always on top: off";
    }

    private void AlwaysOnTopButton_OnClick(object sender, RoutedEventArgs e)
    {
        _viewState.AlwaysOnTop = !_viewState.AlwaysOnTop;
        Topmost = _viewState.AlwaysOnTop;
        UpdateAlwaysOnTopVisual();
        UpdateReadouts();
    }

    private void CreateTextItemAt(Point pointer)
    {
        ResetPasteChain();
        CommitTextEdit();
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        var worldPoint = ViewportMath.ToWorld(
            new ViewPoint(pointer.X, pointer.Y),
            new ViewportState(_viewState.PanX, _viewState.PanY, _viewState.Zoom));
        var nextZIndex = canvas.Items.Count == 0
            ? 0
            : canvas.Items.Min(item => item.ZIndex) - 1;
        var item = new TextItemModel(
            string.Empty,
            worldPoint,
            new WorldSize(280, 100))
        {
            ZIndex = nextZIndex
        };
        canvas.Items.Add(item);
        _viewState.SelectOnly(item.Id);
        RefreshCanvasItems();
        BeginTextEdit(item);
    }

    private void BeginTextEdit(
        TextItemModel item,
        Point? caretElementPoint = null,
        double? previewScrollRatio = null)
    {
        if (_editingItemId == item.Id)
        {
            return;
        }

        CommitTextEdit();
        _viewState.SelectOnly(item.Id);
        if (!_itemElements.TryGetValue(item.Id, out var element))
        {
            RefreshCanvasItems();
            if (!_itemElements.TryGetValue(item.Id, out element))
            {
                return;
            }
        }

        var editor = CreateTextEditor(item);
        element.Padding = new Thickness(12, 12, 5, 12);
        element.Child = editor;
        _editingItemId = item.Id;
        _editingTextBox = editor;
        editor.TextChanged += TextEditor_OnTextChanged;
        editor.PreviewKeyDown += TextEditor_OnPreviewKeyDown;
        editor.LostKeyboardFocus += TextEditor_OnLostKeyboardFocus;
        RefreshItemVisuals();

        Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(() =>
            {
                if (_editingTextBox != editor)
                {
                    return;
                }

                // The preview and editor use different control trees. Keep the
                // original click in the item's local coordinate system, then
                // wait for the editor's own layout before converting it to a
                // character index. Converting directly from ViewportHost while
                // the editor is still measuring makes WPF snap to index zero.
                element.UpdateLayout();
                editor.UpdateLayout();
                editor.Focus();

                var editorScrollViewer = FindDescendantScrollViewer(editor);
                if (previewScrollRatio is double scrollRatio && editorScrollViewer is not null)
                {
                    editorScrollViewer.ScrollToVerticalOffset(
                        scrollRatio * editorScrollViewer.ScrollableHeight);
                    editor.UpdateLayout();
                }

                var caretIndex = editor.Text.Length;
                if (caretElementPoint is Point itemPoint &&
                    editor.ActualWidth > 0 &&
                    editor.ActualHeight > 0)
                {
                    try
                    {
                        var editorPoint = element.TranslatePoint(itemPoint, editor);
                        var clampedPoint = new Point(
                            Math.Clamp(editorPoint.X, 0, Math.Max(0, editor.ActualWidth - 1)),
                            Math.Clamp(editorPoint.Y, 0, Math.Max(0, editor.ActualHeight - 1)));
                        var pointIndex = editor.GetCharacterIndexFromPoint(clampedPoint, snapToText: true);
                        if (pointIndex >= 0)
                        {
                            caretIndex = Math.Clamp(pointIndex, 0, editor.Text.Length);
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // Keep the safe end-of-document fallback when layout
                        // is not ready for coordinate-to-text mapping.
                    }
                    catch (ArgumentException)
                    {
                        // The editor can be replaced while a deferred input
                        // callback is being processed.
                    }
                }

                editor.CaretIndex = caretIndex;
                editor.SelectionLength = 0;
                if (previewScrollRatio is double finalScrollRatio && editorScrollViewer is not null)
                {
                    // Focus and changing the caret can nudge TextBox's native
                    // ScrollViewer. Re-apply the captured thumb position after
                    // the caret has been installed.
                    editorScrollViewer.ScrollToVerticalOffset(
                        finalScrollRatio * editorScrollViewer.ScrollableHeight);
                }
            }));
    }

    private void CommitTextEdit()
    {
        if (_editingTextBox is null || _editingItemId is not Guid itemId)
        {
            return;
        }

        var editor = _editingTextBox;
        var item = FindCurrentItem(itemId) as TextItemModel;
        _editingTextBox = null;
        _editingItemId = null;
        editor.TextChanged -= TextEditor_OnTextChanged;
        editor.PreviewKeyDown -= TextEditor_OnPreviewKeyDown;
        editor.LostKeyboardFocus -= TextEditor_OnLostKeyboardFocus;

        if (item is not null && _itemElements.TryGetValue(itemId, out var element))
        {
            item.MarkdownSource = editor.Text;
            element.Padding = new Thickness(18, 18, 6, 18);
            element.Child = MarkdownPreviewRenderer.CreatePreview(item.MarkdownSource);
        }

        RefreshItemVisuals();
    }

    private void TextEditor_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox editor || _editingItemId is not Guid itemId || editor != _editingTextBox)
        {
            return;
        }

        if (FindCurrentItem(itemId) is not TextItemModel item)
        {
            return;
        }

        item.MarkdownSource = editor.Text;
        _session.NotifyCanvasChanged(_viewState.ActiveCanvasId);
        RefreshItemVisuals();
    }

    private void TextEditor_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox editor || editor != _editingTextBox)
        {
            return;
        }

        var modifiers = Keyboard.Modifiers;
        if (e.Key == Key.Z && modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (editor.CanRedo)
            {
                editor.Redo();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Z && modifiers == ModifierKeys.Control)
        {
            if (editor.CanUndo)
            {
                editor.Undo();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Y && modifiers == ModifierKeys.Control)
        {
            // Ctrl+Y is deliberately not the redo shortcut for Canvas text.
            e.Handled = true;
            return;
        }
    }

    private void TextEditor_OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox editor && editor == _editingTextBox)
        {
            CommitTextEdit();
        }
    }

    private void WindowDragRing_OnMouseMove(object sender, MouseEventArgs e)
    {
        var direction = GetWindowResizeDirection(e.GetPosition(WindowRoot));
        Mouse.OverrideCursor = direction is ResizeDirection resizeDirection
            ? GetWindowResizeCursor(resizeDirection)
            : Cursors.SizeAll;
        e.Handled = true;
    }

    private void WindowDragRing_OnMouseLeave(object sender, MouseEventArgs e)
    {
        Mouse.OverrideCursor = null;
    }

    private void WindowDragRing_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var direction = GetWindowResizeDirection(e.GetPosition(WindowRoot));
        if (direction is ResizeDirection resizeDirection)
        {
            e.Handled = true;
            Mouse.OverrideCursor = GetWindowResizeCursor(resizeDirection);
            NativeWindow.BeginResize(this, resizeDirection);
            return;
        }

        if (e.ClickCount == 2)
        {
            MaximizeButton_OnClick(sender, e);
            e.Handled = true;
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // The native move loop can reject a stale mouse message during
            // minimize/restore. The next gesture remains available.
        }

        e.Handled = true;
    }

    private ResizeDirection? GetWindowResizeDirection(Point pointer)
    {
        if (WindowState == WindowState.Maximized ||
            WindowRoot.ActualWidth <= 0 ||
            WindowRoot.ActualHeight <= 0)
        {
            return null;
        }

        var hitThickness = WindowResizeHitThickness;
        var isLeft = pointer.X <= hitThickness;
        var isRight = pointer.X >= WindowRoot.ActualWidth - hitThickness;
        var isTop = pointer.Y <= hitThickness;
        var isBottom = pointer.Y >= WindowRoot.ActualHeight - hitThickness;

        if (isTop)
        {
            var horizontalProgress = Math.Clamp(pointer.X / WindowRoot.ActualWidth, 0, 1);
            return horizontalProgress <= ResizeCornerFraction
                ? ResizeDirection.TopLeft
                : horizontalProgress >= 1 - ResizeCornerFraction
                    ? ResizeDirection.TopRight
                    : ResizeDirection.Top;
        }

        if (isBottom)
        {
            var horizontalProgress = Math.Clamp(pointer.X / WindowRoot.ActualWidth, 0, 1);
            return horizontalProgress <= ResizeCornerFraction
                ? ResizeDirection.BottomLeft
                : horizontalProgress >= 1 - ResizeCornerFraction
                    ? ResizeDirection.BottomRight
                    : ResizeDirection.Bottom;
        }

        if (isLeft)
        {
            var verticalProgress = Math.Clamp(pointer.Y / WindowRoot.ActualHeight, 0, 1);
            return verticalProgress <= ResizeCornerFraction
                ? ResizeDirection.TopLeft
                : verticalProgress >= 1 - ResizeCornerFraction
                    ? ResizeDirection.BottomLeft
                    : ResizeDirection.Left;
        }

        if (isRight)
        {
            var verticalProgress = Math.Clamp(pointer.Y / WindowRoot.ActualHeight, 0, 1);
            return verticalProgress <= ResizeCornerFraction
                ? ResizeDirection.TopRight
                : verticalProgress >= 1 - ResizeCornerFraction
                    ? ResizeDirection.BottomRight
                    : ResizeDirection.Right;
        }

        return null;
    }

    private static Cursor GetWindowResizeCursor(ResizeDirection direction)
    {
        return direction switch
        {
            ResizeDirection.TopLeft or ResizeDirection.BottomRight => Cursors.SizeNWSE,
            ResizeDirection.TopRight or ResizeDirection.BottomLeft => Cursors.SizeNESW,
            ResizeDirection.Left or ResizeDirection.Right => Cursors.SizeWE,
            ResizeDirection.Top or ResizeDirection.Bottom => Cursors.SizeNS,
            _ => Cursors.SizeAll
        };
    }

    private void ViewportHost_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        var pointer = e.GetPosition(ViewportHost);

        // The outer viewport owns Canvas selection and drag gestures, but a
        // TextItem's native ScrollBar must receive the original left-button
        // event. This keeps scrolling usable before the Item is selected and
        // prevents the scrollbar thumb/track from being mistaken for an Item
        // resize or move gesture.
        if (IsInsideScrollBar(source))
        {
            return;
        }

        if (TryGetBorderResizeHandle(source, pointer, out var resizeHandle))
        {
            if (FindCurrentItem(resizeHandle.ItemId) is ItemModel resizeItem)
            {
                BringItemToFront(resizeItem);
                if (!_viewState.IsItemSelected(resizeItem.Id))
                {
                    _viewState.SelectOnly(resizeItem.Id);
                }
            }

            if (_editingTextBox is not null)
            {
                CommitTextEdit();
            }

            BeginResizeGesture(resizeHandle, pointer);
            e.Handled = true;
            return;
        }

        if (_editingTextBox is not null)
        {
            if (IsDescendantOf(source, _editingTextBox))
            {
                return;
            }

            CommitTextEdit();
        }

        if (TryGetItemIdAt(source, pointer, includeCaption: false, includeResizeMargin: false, out var itemId))
        {
            if (e.ClickCount >= 2 && FindCurrentItem(itemId) is TextItemModel textItem)
            {
                Point? caretElementPoint = null;
                double? previewScrollRatio = null;
                if (_itemElements.TryGetValue(itemId, out var itemElement))
                {
                    try
                    {
                        previewScrollRatio = TryGetVerticalScrollRatio(itemElement.Child);
                        caretElementPoint = ViewportHost.TranslatePoint(pointer, itemElement);
                    }
                    catch (InvalidOperationException)
                    {
                        // Keep the end-of-document fallback if the visual tree
                        // is being rebuilt during the double-click.
                    }
                    catch (ArgumentException)
                    {
                        // Keep the safe fallback for a detached visual.
                    }
                }

                BringItemToFront(textItem);
                BeginTextEdit(textItem, caretElementPoint, previewScrollRatio);
                e.Handled = true;
                return;
            }

            BeginItemDrag(itemId, pointer);
            e.Handled = true;
            return;
        }

        if (e.ClickCount >= 2)
        {
            CreateTextItemAt(e.GetPosition(ViewportHost));
            e.Handled = true;
            return;
        }

        BeginMarquee(pointer);
        e.Handled = true;
    }

    private void ViewportHost_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_editingTextBox is not null && IsDescendantOf(e.OriginalSource as DependencyObject, _editingTextBox))
        {
            return;
        }

        if (_externalDragPreviewActive)
        {
            CloseExternalDragPreview();
            ViewportHost.ReleaseMouseCapture();
            e.Handled = true;
        }
        else if (_itemDragActive)
        {
            FinishItemDrag();
            e.Handled = true;
        }
        else if (_resizeActive)
        {
            FinishResizeGesture();
            e.Handled = true;
        }
        else if (_marqueeActive)
        {
            FinishMarquee();
            e.Handled = true;
        }
    }

    private void ViewportHost_OnMouseMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(ViewportHost);

        if (_externalDragPreviewActive)
        {
            UpdateExternalDragPreviewPosition();
            return;
        }

        if (_itemDragActive && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateItemDrag(point);
            UpdateDeleteAreaDropTarget(AreDraggedItemsOverDeleteArea());
            if (_itemDragExternalEligible && !IsPointerInsideWindow())
            {
                BeginExternalDragPreviewOrDrag();
                return;
            }
        }
        else if (_resizeActive && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateResizeGesture(point);
        }
        else if (_marqueeActive && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateMarquee(point);
        }
        else if (_panGestureActive && e.RightButton == MouseButtonState.Pressed)
        {
            var delta = point - _panStartPointer;
            if (!_panGestureMoved && delta.Length >= PanThreshold)
            {
                _panGestureMoved = true;
            }

            if (_panGestureMoved)
            {
                _viewState.PanX = _panStartX + delta.X;
                _viewState.PanY = _panStartY + delta.Y;
                UpdateViewportVisual();
            }
        }

        if (!_itemDragActive && !_resizeActive && !_marqueeActive && !_panGestureActive)
        {
            UpdateResizeCursor(e.OriginalSource as DependencyObject, point);
        }
        else
        {
            Mouse.OverrideCursor = null;
        }

        if (!_itemDragActive && !_resizeActive && !_marqueeActive)
        {
            var hoveredItemId = TryGetItemIdAt(
                    e.OriginalSource as DependencyObject,
                    point,
                    includeCaption: false,
                    includeResizeMargin: false,
                    out var itemId)
                ? itemId
                : (Guid?)null;
            if (_viewState.HoveredItemId != hoveredItemId)
            {
                _viewState.SetHoveredItem(hoveredItemId);
                RefreshItemVisuals();
            }
        }

    }

    private void ViewportHost_OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (_externalDragPreviewActive)
        {
            UpdateExternalDragPreviewPosition();
            return;
        }

        if (_itemDragActive)
        {
            UpdateDeleteAreaDropTarget(AreDraggedItemsOverDeleteArea());
            return;
        }

        if (!_resizeActive)
        {
            Mouse.OverrideCursor = null;
        }

        if (!_itemDragActive && !_resizeActive && !_marqueeActive && _viewState.HoveredItemId is not null)
        {
            _viewState.SetHoveredItem(null);
            RefreshItemVisuals();
        }
    }

    private void ViewportHost_OnDragOver(object sender, DragEventArgs e)
    {
        if (IsInsideTextEditor(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (IsInternalExternalDrag(e.Data))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = HasSupportedExternalData(e.Data)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void ViewportHost_OnDrop(object sender, DragEventArgs e)
    {
        if (IsInsideTextEditor(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (IsInternalExternalDrag(e.Data))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var drafts = ReadExternalItems(e.Data);
        if (drafts.Count == 0)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        ResetPasteChain();
        CreateExternalItems(drafts, ToWorldPoint(e.GetPosition(ViewportHost)), repeatIndex: 0);
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void BeginItemDrag(Guid itemId, Point pointer)
    {
        ResetPasteChain();
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        var item = canvas.Items.FirstOrDefault(candidate => candidate.Id == itemId);
        if (item is null)
        {
            return;
        }

        var scrollItems = _viewState.IsItemSelected(itemId)
            ? canvas.Items.Where(candidate => _viewState.IsItemSelected(candidate.Id))
            : new[] { item };
        _itemDragTextScrollRatios = CaptureTextScrollRatios(scrollItems);

        BringItemToFront(item);

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _viewState.ToggleItemSelection(itemId);
            RefreshItemVisuals();
            ScheduleTextScrollRestores(_itemDragTextScrollRatios);
            _itemDragTextScrollRatios = new Dictionary<Guid, double>();
            return;
        }

        if (!_viewState.IsItemSelected(itemId))
        {
            _viewState.SelectOnly(itemId);
        }

        var selectedItems = canvas.Items
            .Where(candidate => _viewState.IsItemSelected(candidate.Id))
            .ToArray();
        var selectedItemIds = selectedItems.Select(candidate => candidate.Id).ToArray();
        _itemDragExternalArmed = selectedItemIds.Length > 0 &&
                                 selectedItemIds.All(itemId => _externalDragArmedItemIds.Contains(itemId));

        _itemDragExternalEligible = selectedItems.Length > 0 &&
                                     selectedItems.All(candidate => candidate is not TextItemModel);
        _itemDragStartPositions = canvas.Items
            .Where(item => _viewState.IsItemSelected(item.Id))
            .ToDictionary(item => item.Id, item => item.Position);
        _leftGestureStartPointer = pointer;
        _itemDragActive = true;
        ViewportHost.CaptureMouse();
        RefreshItemVisuals();
        ScheduleTextScrollRestores(_itemDragTextScrollRatios);
    }

    private void BringItemToFront(ItemModel item)
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        var highestZIndex = canvas.Items.Count == 0
            ? item.ZIndex
            : canvas.Items.Max(candidate => candidate.ZIndex);
        if (item.ZIndex >= highestZIndex)
        {
            return;
        }

        item.ZIndex = highestZIndex + 1;
        if (_itemElements.TryGetValue(item.Id, out var element))
        {
            Panel.SetZIndex(element, item.ZIndex);
        }

        _session.NotifyCanvasChanged(canvas.Id);
    }

    private void UpdateItemDrag(Point pointer)
    {
        var delta = (pointer - _leftGestureStartPointer) / _viewState.Zoom;
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        foreach (var item in canvas.Items)
        {
            if (_itemDragStartPositions.TryGetValue(item.Id, out var startPosition))
            {
                item.Position = new WorldPoint(startPosition.X + delta.X, startPosition.Y + delta.Y);
            }
        }

        _session.NotifyCanvasChanged(canvas.Id);
        RefreshItemVisuals();
    }

    private void BeginExternalDragPreviewOrDrag()
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        var itemIds = _itemDragStartPositions.Keys.ToArray();
        var selectedItems = canvas?.Items
            .Where(item => itemIds.Contains(item.Id))
            .OrderBy(item => item.ZIndex)
            .ToArray() ?? Array.Empty<ItemModel>();
        var isArmed = _itemDragExternalArmed;
        var data = isArmed
            ? CreateItemDataObject(selectedItems, forExternalDrag: true)
            : null;

        RestoreDraggedItemsToStartPositions();
        _itemDragActive = false;
        _itemDragExternalEligible = false;
        _itemDragExternalArmed = false;
        _itemDragStartPositions = new Dictionary<Guid, WorldPoint>();
        UpdateDeleteAreaDropTarget(false);
        RefreshItemVisuals();

        if (itemIds.Length == 0)
        {
            ViewportHost.ReleaseMouseCapture();
            return;
        }

        if (data is null)
        {
            BeginExternalDragPreview(itemIds, armed: false);
            ViewportHost.CaptureMouse();
            return;
        }

        BeginExternalDragPreview(itemIds, armed: true);
        ViewportHost.ReleaseMouseCapture();
        try
        {
            DragDrop.DoDragDrop(ViewportHost, data, DragDropEffects.Copy);
        }
        catch (ExternalException)
        {
        }
        catch (InvalidOperationException)
        {
        }

        CloseExternalDragPreview();
        RefreshItemVisuals();
    }

    private void BeginExternalDragPreview(IReadOnlyList<Guid> itemIds, bool armed)
    {
        if (itemIds.Count == 0)
        {
            return;
        }

        CloseExternalDragPreview();
        var content = new Grid
        {
            Width = 58,
            Height = 58,
            Background = Brushes.Transparent
        };
        var firstItemId = itemIds[0];
        if (_itemElements.TryGetValue(firstItemId, out var itemElement))
        {
            content.Children.Add(new Rectangle
            {
                Fill = new VisualBrush(itemElement)
                {
                    Stretch = Stretch.Uniform,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                },
                Opacity = 0.92,
                IsHitTestVisible = false
            });
        }
        else
        {
            content.Children.Add(new TextBlock
            {
                Text = "•",
                Foreground = new SolidColorBrush(Color.FromRgb(223, 229, 231)),
                FontSize = 30,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        if (itemIds.Count > 1)
        {
            content.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(230, 32, 39, 43)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(210, 175, 184, 188)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4, 1, 4, 1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock
                {
                    Text = itemIds.Count.ToString(),
                    Foreground = new SolidColorBrush(Color.FromRgb(230, 236, 238)),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
        }

        _externalDragPreviewSurface = new Border
        {
            Width = 58,
            Height = 58,
            Background = new SolidColorBrush(Color.FromArgb(35, 23, 28, 31)),
            BorderBrush = new SolidColorBrush(armed
                ? ExternalDragArmedColor
                : Color.FromArgb(210, 116, 128, 134)),
            BorderThickness = new Thickness(armed ? 2.2 : 1.2),
            CornerRadius = new CornerRadius(9),
            Child = content,
            IsHitTestVisible = false
        };
        _externalDragPreviewWindow = new Window
        {
            Width = 58,
            Height = 58,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Focusable = false,
            IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = _externalDragPreviewSurface
        };
        _externalDragPreviewActive = true;
        _externalDragPreviewWindow.Show();
        NativeWindow.ConfigureClickThroughPreview(_externalDragPreviewWindow);
        UpdateExternalDragPreviewPosition();
        _externalDragPreviewTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _externalDragPreviewTimer.Tick += (_, _) => UpdateExternalDragPreviewPosition();
        _externalDragPreviewTimer.Start();
    }

    private void UpdateExternalDragPreviewPosition()
    {
        if (_externalDragPreviewWindow is null)
        {
            return;
        }

        var cursor = NativeWindow.GetCursorScreenPoint(this);
        _externalDragPreviewWindow.Left = cursor.X - (_externalDragPreviewWindow.Width / 2);
        _externalDragPreviewWindow.Top = cursor.Y - (_externalDragPreviewWindow.Height / 2);
    }

    private void CloseExternalDragPreview()
    {
        _externalDragPreviewActive = false;
        _externalDragPreviewTimer?.Stop();
        _externalDragPreviewTimer = null;
        var previewWindow = _externalDragPreviewWindow;
        _externalDragPreviewWindow = null;
        _externalDragPreviewSurface = null;
        if (previewWindow is not null)
        {
            previewWindow.Close();
        }
    }

    private void RestoreDraggedItemsToStartPositions()
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            return;
        }

        foreach (var item in canvas.Items)
        {
            if (_itemDragStartPositions.TryGetValue(item.Id, out var startPosition))
            {
                item.Position = startPosition;
            }
        }

        _session.NotifyCanvasChanged(canvas.Id);
    }

    private void FinishItemDrag()
    {
        var shouldDelete = _deleteAreaDropTargetActive || AreDraggedItemsOverDeleteArea();
        var draggedItemIds = _itemDragStartPositions.Keys.ToArray();
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (shouldDelete && canvas is not null)
        {
            foreach (var item in canvas.Items)
            {
                if (_itemDragStartPositions.TryGetValue(item.Id, out var startPosition))
                {
                    item.Position = startPosition;
                }
            }
        }

        _itemDragActive = false;
        _itemDragExternalEligible = false;
        _itemDragExternalArmed = false;
        _itemDragStartPositions = new Dictionary<Guid, WorldPoint>();
        ViewportHost.ReleaseMouseCapture();
        UpdateDeleteAreaDropTarget(false);

        if (shouldDelete && draggedItemIds.Length > 0)
        {
            DeleteSelectedItems(draggedItemIds);
        }
        else
        {
            RefreshItemVisuals();
            ScheduleTextScrollRestores(_itemDragTextScrollRatios);
        }

        _itemDragTextScrollRatios = new Dictionary<Guid, double>();
    }

    private void BeginMarquee(Point pointer)
    {
        ResetPasteChain();
        _marqueeAdditive = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        _marqueeBaseSelection = _marqueeAdditive
            ? _viewState.SelectedItemIds.ToHashSet()
            : new HashSet<Guid>();
        if (!_marqueeAdditive)
        {
            _viewState.ClearSelection();
            RefreshItemVisuals();
        }

        _leftGestureStartPointer = pointer;
        _marqueeActive = true;
        _marqueeMoved = false;
        ViewportHost.CaptureMouse();
    }

    private void UpdateMarquee(Point pointer)
    {
        var delta = pointer - _leftGestureStartPointer;
        if (!_marqueeMoved && delta.Length < PanThreshold)
        {
            return;
        }

        _marqueeMoved = true;
        var left = Math.Min(_leftGestureStartPointer.X, pointer.X);
        var top = Math.Min(_leftGestureStartPointer.Y, pointer.Y);
        var width = Math.Abs(delta.X);
        var height = Math.Abs(delta.Y);
        MarqueeLayer.Children.Clear();
        var rectangle = new Rectangle
        {
            Width = width,
            Height = height,
            Fill = new SolidColorBrush(Color.FromArgb(35, 70, 157, 255)),
            Stroke = new SolidColorBrush(Color.FromArgb(220, 70, 157, 255)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 3 }
        };
        Canvas.SetLeft(rectangle, left);
        Canvas.SetTop(rectangle, top);
        MarqueeLayer.Children.Add(rectangle);
        ApplyMarqueeSelection(pointer);
    }

    private void FinishMarquee()
    {
        if (_marqueeMoved)
        {
            var pointer = Mouse.GetPosition(ViewportHost);
            ApplyMarqueeSelection(pointer);
        }
        else if (!_marqueeAdditive)
        {
            _viewState.ClearSelection();
        }

        _marqueeActive = false;
        _marqueeMoved = false;
        MarqueeLayer.Children.Clear();
        ViewportHost.ReleaseMouseCapture();
        RefreshItemVisuals();
    }

    private void ApplyMarqueeSelection(Point pointer)
    {
        var worldBounds = CreateWorldBounds(_leftGestureStartPointer, pointer);
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        var matches = canvas?.Items
            .Where(item => item.Bounds.Intersects(worldBounds))
            .Select(item => item.Id)
            .ToArray() ?? Array.Empty<Guid>();

        _viewState.SetSelection(_marqueeBaseSelection.Concat(matches).Distinct());
        RefreshItemVisuals();
    }

    private void BeginResizeGesture(ResizeHandle resizeHandle, Point pointer)
    {
        ResetPasteChain();
        var item = FindCurrentItem(resizeHandle.ItemId);
        if (item is null || !_viewState.IsItemSelected(item.Id) || _viewState.SelectedItemIds.Count != 1)
        {
            return;
        }

        _resizeHandle = resizeHandle;
        _resizeStartPosition = item.Position;
        _resizeStartSize = item.Size;
        _leftGestureStartPointer = pointer;
        _resizeActive = true;
        ViewportHost.CaptureMouse();
    }

    private void UpdateResizeGesture(Point pointer)
    {
        if (_resizeHandle is null)
        {
            return;
        }

        var item = FindCurrentItem(_resizeHandle.ItemId);
        if (item is null)
        {
            return;
        }

        var delta = (pointer - _leftGestureStartPointer) / _viewState.Zoom;
        var resized = _resizeHandle.Kind == ResizeKind.MediaAspect
            ? ItemInteractionMath.ResizeMediaBounds(
                _resizeStartPosition,
                _resizeStartSize,
                delta.X,
                delta.Y,
                (ResizeEdges)_resizeHandle.Edge)
            : ItemInteractionMath.ResizeTextBounds(
                _resizeStartPosition,
                _resizeStartSize,
                delta.X,
                delta.Y,
                (ResizeEdges)_resizeHandle.Edge);
        item.Position = resized.Position;
        item.Size = resized.Size;
        RefreshItemVisuals();
        _session.NotifyCanvasChanged(_viewState.ActiveCanvasId);
    }

    private void FinishResizeGesture()
    {
        _resizeActive = false;
        _resizeHandle = null;
        ViewportHost.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        RefreshItemVisuals();
    }

    private WorldRect CreateWorldBounds(Point start, Point end)
    {
        var state = new ViewportState(_viewState.PanX, _viewState.PanY, _viewState.Zoom);
        var startWorld = ViewportMath.ToWorld(new ViewPoint(start.X, start.Y), state);
        var endWorld = ViewportMath.ToWorld(new ViewPoint(end.X, end.Y), state);
        return new WorldRect(
            Math.Min(startWorld.X, endWorld.X),
            Math.Min(startWorld.Y, endWorld.Y),
            Math.Abs(endWorld.X - startWorld.X),
            Math.Abs(endWorld.Y - startWorld.Y));
    }

    private bool TryGetBorderResizeHandle(
        DependencyObject? source,
        Point pointer,
        out ResizeHandle resizeHandle)
    {
        resizeHandle = null!;
        if (_viewState.SelectedItemIds.Count > 1 ||
            !TryGetItemIdAt(
                source,
                pointer,
                includeCaption: false,
                includeResizeMargin: true,
                out var itemId) ||
            !_itemElements.TryGetValue(itemId, out var element) ||
            FindCurrentItem(itemId) is not ItemModel item)
        {
            return false;
        }

        // TextItems can be resized directly from their invisible border even
        // before selection. The resize gesture selects the Item on press.
        // Preserve the existing single-selection requirement for media.
        if (item is not TextItemModel && !_viewState.IsItemSelected(itemId))
        {
            return false;
        }

        try
        {
            FrameworkElement hitSurface = element;
            if (item is not TextItemModel &&
                _itemVisualSurfaces.TryGetValue(item.Id, out var visualSurface) &&
                visualSurface.ActualWidth > 0 &&
                visualSurface.ActualHeight > 0)
            {
                hitSurface = visualSurface;
            }

            var width = hitSurface.ActualWidth > 0
                ? hitSurface.ActualWidth
                : hitSurface == element
                    ? item.Size.Width
                    : 0;
            var height = hitSurface.ActualHeight > 0
                ? hitSurface.ActualHeight
                : hitSurface == element
                    ? item.Size.Height
                    : 0;
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            var bounds = hitSurface
                .TransformToAncestor(ViewportHost)
                .TransformBounds(new Rect(0, 0, Math.Max(1, width), Math.Max(1, height)));
            var hitBounds = bounds;
            var isMedia = item is not TextItemModel;
            if (isMedia)
            {
                hitBounds.Inflate(MediaResizeHitOutside, MediaResizeHitOutside);
            }

            if (!hitBounds.Contains(pointer))
            {
                return false;
            }

            var hitThickness = Math.Min(
                isMedia ? MediaResizeHitThickness : ResizeBorderHitThickness,
                Math.Max(1, Math.Min(bounds.Width, bounds.Height) / 2));
            var edge = GetResizeEdge(bounds, pointer, hitThickness);

            if ((int)edge == 0)
            {
                return false;
            }

            resizeHandle = new ResizeHandle(
                itemId,
                item is TextItemModel
                    ? ResizeKind.TextBounds
                    : ResizeKind.MediaAspect,
                edge);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static ResizeEdge GetResizeEdge(Rect bounds, Point pointer, double hitThickness)
    {
        var nearLeft = Math.Abs(pointer.X - bounds.Left) <= hitThickness;
        var nearRight = Math.Abs(pointer.X - bounds.Right) <= hitThickness;
        var nearTop = Math.Abs(pointer.Y - bounds.Top) <= hitThickness;
        var nearBottom = Math.Abs(pointer.Y - bounds.Bottom) <= hitThickness;

        // On very small Items both opposing edge bands can overlap. Keep the
        // closest side so a resize never produces an invalid Left|Right or
        // Top|Bottom handle.
        if (nearLeft && nearRight)
        {
            if (Math.Abs(pointer.X - bounds.Left) <= Math.Abs(pointer.X - bounds.Right))
            {
                nearRight = false;
            }
            else
            {
                nearLeft = false;
            }
        }

        if (nearTop && nearBottom)
        {
            if (Math.Abs(pointer.Y - bounds.Top) <= Math.Abs(pointer.Y - bounds.Bottom))
            {
                nearBottom = false;
            }
            else
            {
                nearTop = false;
            }
        }

        if (nearLeft || nearRight)
        {
            var verticalProgress = bounds.Height <= 0
                ? 0.5
                : Math.Clamp((pointer.Y - bounds.Top) / bounds.Height, 0, 1);
            var edge = nearLeft ? ResizeEdge.Left : ResizeEdge.Right;
            if (verticalProgress <= ResizeCornerFraction)
            {
                edge |= ResizeEdge.Top;
            }
            else if (verticalProgress >= 1 - ResizeCornerFraction)
            {
                edge |= ResizeEdge.Bottom;
            }

            return edge;
        }

        if (nearTop || nearBottom)
        {
            var horizontalProgress = bounds.Width <= 0
                ? 0.5
                : Math.Clamp((pointer.X - bounds.Left) / bounds.Width, 0, 1);
            var edge = nearTop ? ResizeEdge.Top : ResizeEdge.Bottom;
            if (horizontalProgress <= ResizeCornerFraction)
            {
                edge |= ResizeEdge.Left;
            }
            else if (horizontalProgress >= 1 - ResizeCornerFraction)
            {
                edge |= ResizeEdge.Right;
            }

            return edge;
        }

        return (ResizeEdge)0;
    }

    private void UpdateResizeCursor(DependencyObject? source, Point pointer)
    {
        if (TryGetBorderResizeHandle(source, pointer, out var resizeHandle))
        {
            Mouse.OverrideCursor = GetResizeCursor(resizeHandle.Edge);
        }
        else
        {
            Mouse.OverrideCursor = null;
        }
    }

    private static Cursor GetResizeCursor(ResizeEdge edge)
    {
        return edge switch
        {
            ResizeEdge.TopLeft or ResizeEdge.BottomRight => Cursors.SizeNWSE,
            ResizeEdge.TopRight or ResizeEdge.BottomLeft => Cursors.SizeNESW,
            ResizeEdge.Left or ResizeEdge.Right => Cursors.SizeWE,
            ResizeEdge.Top or ResizeEdge.Bottom => Cursors.SizeNS,
            _ => Cursors.Hand
        };
    }

    private bool TryGetItemIdAt(
        DependencyObject? source,
        Point pointer,
        bool includeCaption,
        bool includeResizeMargin,
        out Guid itemId)
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (canvas is null)
        {
            itemId = Guid.Empty;
            return false;
        }

        foreach (var item in canvas.Items.OrderByDescending(candidate => candidate.ZIndex))
        {
            if (!TryGetItemRenderedBounds(item, ViewportHost, includeCaption, out var bounds))
            {
                continue;
            }

            if (includeResizeMargin && item is not TextItemModel)
            {
                bounds.Inflate(MediaResizeHitOutside, MediaResizeHitOutside);
            }

            if (bounds.Contains(pointer))
            {
                itemId = item.Id;
                return true;
            }
        }

        itemId = Guid.Empty;
        return false;
    }

    private bool TryGetItemRenderedBounds(
        ItemModel item,
        Visual ancestor,
        bool includeCaption,
        out Rect bounds)
    {
        bounds = Rect.Empty;
        if (!_itemElements.TryGetValue(item.Id, out var element))
        {
            return false;
        }

        FrameworkElement surface = element;
        if (item is not TextItemModel)
        {
            if (!_itemVisualSurfaces.TryGetValue(item.Id, out var visualSurface))
            {
                return false;
            }

            surface = visualSurface;
        }

        if (!TryGetElementBounds(surface, ancestor, out bounds))
        {
            return false;
        }

        if (includeCaption && _itemCaptions.TryGetValue(item.Id, out var caption) &&
            TryGetElementBounds(caption, ancestor, out var captionBounds))
        {
            bounds = Rect.Union(bounds, captionBounds);
        }

        return !bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0;
    }

    private static bool TryGetElementBounds(
        FrameworkElement element,
        Visual ancestor,
        out Rect bounds)
    {
        bounds = Rect.Empty;
        var width = element.ActualWidth;
        var height = element.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        try
        {
            bounds = element
                .TransformToAncestor(ancestor)
                .TransformBounds(new Rect(0, 0, width, height));
            return !bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private ItemModel? FindCurrentItem(Guid itemId)
    {
        return _session.FindCanvas(_viewState.ActiveCanvasId)?.Items.FirstOrDefault(item => item.Id == itemId);
    }

    private static DependencyObject? GetVisualParent(DependencyObject source)
    {
        if (source is Visual || source is System.Windows.Media.Media3D.Visual3D)
        {
            return VisualTreeHelper.GetParent(source);
        }

        return source is FrameworkContentElement contentElement
            ? contentElement.Parent
            : null;
    }

    private static ScrollViewer? FindDescendantScrollViewer(DependencyObject? source)
    {
        if (source is null)
        {
            return null;
        }

        if (source is ScrollViewer scrollViewer)
        {
            return scrollViewer;
        }

        if (source is Control control)
        {
            control.ApplyTemplate();
        }

        if (source is not Visual && source is not System.Windows.Media.Media3D.Visual3D)
        {
            return null;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(source); index++)
        {
            var result = FindDescendantScrollViewer(VisualTreeHelper.GetChild(source, index));
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }

    private static double? TryGetVerticalScrollRatio(DependencyObject? source)
    {
        var scrollViewer = FindDescendantScrollViewer(source);
        if (scrollViewer is null)
        {
            return null;
        }

        if (scrollViewer.ScrollableHeight <= 0)
        {
            return null;
        }

        return Math.Clamp(
            scrollViewer.VerticalOffset / scrollViewer.ScrollableHeight,
            0,
            1);
    }

    private void ScheduleTextScrollRestores(IReadOnlyDictionary<Guid, double> ratios)
    {
        var pending = ratios.ToArray();
        if (pending.Length == 0)
        {
            return;
        }

        Dispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() =>
            {
                foreach (var entry in pending)
                {
                    if (_itemElements.TryGetValue(entry.Key, out var textElement))
                    {
                        RestoreVerticalScrollRatio(textElement.Child, entry.Value);
                    }
                }
            }));
    }

    private static void RestoreVerticalScrollRatio(DependencyObject? source, double ratio)
    {
        var scrollViewer = FindDescendantScrollViewer(source);
        if (scrollViewer is null)
        {
            return;
        }

        scrollViewer.UpdateLayout();
        if (scrollViewer.ScrollableHeight > 0)
        {
            scrollViewer.ScrollToVerticalOffset(
                Math.Clamp(ratio, 0, 1) * scrollViewer.ScrollableHeight);
        }
    }

    private static bool IsDescendantOf(DependencyObject? source, DependencyObject ancestor)
    {
        for (var current = source; current is not null; current = GetVisualParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInsideScrollViewer(DependencyObject? source)
    {
        for (var current = source; current is not null; current = GetVisualParent(current))
        {
            if (current is ScrollViewer)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInsideScrollBar(DependencyObject? source)
    {
        for (var current = source; current is not null; current = GetVisualParent(current))
        {
            if (current is ScrollBar)
            {
                return true;
            }
        }

        return false;
    }

    private void ArmExternalDragItems(Guid itemId)
    {
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        var clickedItem = canvas?.Items.FirstOrDefault(item => item.Id == itemId);
        if (clickedItem is null || clickedItem is TextItemModel)
        {
            return;
        }

        var itemIds = _viewState.IsItemSelected(itemId)
            ? canvas!.Items
                .Where(item => _viewState.IsItemSelected(item.Id))
                .Where(item => item is not TextItemModel)
                .Select(item => item.Id)
            : new[] { itemId };
        _externalDragArmedItemIds.UnionWith(itemIds);
        RefreshItemVisuals();
    }

    private void ClearExternalDragArmedItemsIfOutside(DependencyObject? source, Point pointer)
    {
        if (_externalDragArmedItemIds.Count == 0 || IsArmedItemIconAt(source, pointer))
        {
            return;
        }

        _externalDragArmedItemIds.Clear();
        RefreshItemVisuals();
    }

    private bool IsArmedItemIconAt(DependencyObject? source, Point pointer)
    {
        return TryGetItemIdAt(
                   source,
                   pointer,
                   includeCaption: false,
                   includeResizeMargin: false,
                   out var itemId) &&
               _externalDragArmedItemIds.Contains(itemId);
    }

    private void ViewportHost_OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        var pointer = e.GetPosition(ViewportHost);
        if (e.ClickCount >= 2 &&
            TryGetItemIdAt(source, pointer, includeCaption: false, includeResizeMargin: false, out var itemId) &&
            FindCurrentItem(itemId) is ItemModel { } item &&
            item is not TextItemModel)
        {
            ArmExternalDragItems(itemId);
            _rightDoubleArmHandled = true;
            _rightClickItemId = itemId;
            _panGestureActive = false;
            _panGestureMoved = false;
            ViewportHost.ReleaseMouseCapture();
            e.Handled = true;
            return;
        }

        _rightDoubleArmHandled = false;
        _rightClickItemId = TryGetItemIdAt(
            source,
            pointer,
            includeCaption: false,
            includeResizeMargin: false,
            out var clickedItemId)
            ? clickedItemId
            : null;
        ClearExternalDragArmedItemsIfOutside(source, pointer);
        if (_editingTextBox is not null)
        {
            if (IsInsideTextEditor(e.OriginalSource as DependencyObject))
            {
                return;
            }

            CommitTextEdit();
        }

        ResetPasteChain();
        _panGestureActive = true;
        _panGestureMoved = false;
        _panStartPointer = e.GetPosition(ViewportHost);
        _panStartX = _viewState.PanX;
        _panStartY = _viewState.PanY;
        ViewportHost.CaptureMouse();
        e.Handled = true;
    }

    private void ViewportHost_OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_rightDoubleArmHandled)
        {
            _rightDoubleArmHandled = false;
            _rightClickItemId = null;
            _panGestureActive = false;
            _panGestureMoved = false;
            ViewportHost.ReleaseMouseCapture();
            e.Handled = true;
            return;
        }

        var wasPan = _panGestureMoved;
        var wasOnItem = _rightClickItemId is not null;
        _panGestureActive = false;
        _panGestureMoved = false;
        _rightClickItemId = null;
        ViewportHost.ReleaseMouseCapture();
        if (!wasPan && !wasOnItem)
        {
            ShowCanvasContextMenu(Mouse.GetPosition(ViewportHost));
        }
        e.Handled = true;
    }

    private void ViewportHost_OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        var pointer = e.GetPosition(ViewportHost);
        if ((_editingTextBox is not null && IsDescendantOf(source, _editingTextBox)) ||
            IsActiveTextItemScrollSource(source, pointer))
        {
            return;
        }

        ResetPasteChain();
        var state = new ViewportState(_viewState.PanX, _viewState.PanY, _viewState.Zoom);
        var factor = e.Delta > 0
            ? ViewportMath.DefaultZoomStep
            : 1 / ViewportMath.DefaultZoomStep;
        var zoomed = ViewportMath.ZoomAround(new ViewPoint(pointer.X, pointer.Y), state, factor);

        _viewState.PanX = zoomed.PanX;
        _viewState.PanY = zoomed.PanY;
        _viewState.Zoom = zoomed.Zoom;
        UpdateViewportVisual();
        UpdateReadouts();
        e.Handled = true;
    }

    private bool IsActiveTextItemScrollSource(DependencyObject? source, Point pointer)
    {
        // Preview and editing TextItems use different native control trees.
        // Resolve the active Item from the pointer bounds instead of requiring
        // the original source to expose a particular ScrollViewer ancestor.
        if (!TryGetItemIdAt(
                source,
                pointer,
                includeCaption: false,
                includeResizeMargin: false,
                out var itemId))
        {
            return false;
        }

        return FindCurrentItem(itemId) is TextItemModel &&
               _viewState.IsItemSelected(itemId);
    }

    private void UpdateViewportVisual()
    {
        if (CanvasScaleTransform is null || CanvasTranslateTransform is null)
        {
            return;
        }

        CanvasScaleTransform.ScaleX = _viewState.Zoom;
        CanvasScaleTransform.ScaleY = _viewState.Zoom;
        CanvasTranslateTransform.X = _viewState.PanX;
        CanvasTranslateTransform.Y = _viewState.PanY;
        ApplyGridSettings();
    }

    private void ResetViewportToOverview()
    {
        var viewportWidth = ViewportHost.ActualWidth;
        var viewportHeight = ViewportHost.ActualHeight;
        var canvas = _session.FindCanvas(_viewState.ActiveCanvasId);
        if (viewportWidth <= 0 || viewportHeight <= 0 || canvas is null || canvas.Items.Count == 0)
        {
            _viewState.PanX = 0;
            _viewState.PanY = 0;
            _viewState.Zoom = 1;
            UpdateViewportVisual();
            UpdateReadouts();
            return;
        }

        var minX = canvas.Items.Min(item => item.Position.X);
        var minY = canvas.Items.Min(item => item.Position.Y);
        var maxX = canvas.Items.Max(item => item.Position.X + item.Size.Width);
        var maxY = canvas.Items.Max(item => item.Position.Y + item.Size.Height);
        var contentWidth = Math.Max(1, maxX - minX);
        var contentHeight = Math.Max(1, maxY - minY);
        var availableWidth = Math.Max(1, viewportWidth - (OverviewPadding * 2));
        var availableHeight = Math.Max(1, viewportHeight - (OverviewPadding * 2));
        _viewState.Zoom = ViewportMath.ClampZoom(Math.Min(
            availableWidth / contentWidth,
            availableHeight / contentHeight));
        _viewState.PanX = (viewportWidth - contentWidth * _viewState.Zoom) / 2 - minX * _viewState.Zoom;
        _viewState.PanY = (viewportHeight - contentHeight * _viewState.Zoom) / 2 - minY * _viewState.Zoom;
        UpdateViewportVisual();
        UpdateReadouts();
    }

    private void ResetViewportToInitialZoomPreservingCenter()
    {
        var viewportWidth = ViewportHost.ActualWidth;
        var viewportHeight = ViewportHost.ActualHeight;
        if (viewportWidth <= 0 || viewportHeight <= 0)
        {
            _viewState.Zoom = 1;
            UpdateViewportVisual();
            UpdateReadouts();
            return;
        }

        var center = new ViewPoint(viewportWidth / 2, viewportHeight / 2);
        var currentState = new ViewportState(_viewState.PanX, _viewState.PanY, _viewState.Zoom);
        var worldCenter = ViewportMath.ToWorld(center, currentState);
        var initialZoom = ViewportMath.ClampZoom(1);
        _viewState.Zoom = initialZoom;
        _viewState.PanX = center.X - worldCenter.X * initialZoom;
        _viewState.PanY = center.Y - worldCenter.Y * initialZoom;
        UpdateViewportVisual();
        UpdateReadouts();
    }

    private static string FormatManagedBytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes}B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024d:0.0}KB";
        }

        if (bytes < 1024L * 1024 * 1024)
        {
            return $"{bytes / (1024d * 1024):0.0}MB";
        }

        return $"{bytes / (1024d * 1024 * 1024):0.0}GB";
    }

    private void UpdateReadouts()
    {
        if (RestoreButton is null ||
            ClearDeleteHistoryButton is null ||
            ManagedMemoryReadout is null)
        {
            return;
        }

        RestoreButton.IsEnabled = _session.DeleteHistory.Count > 0;
        ClearDeleteHistoryButton.IsEnabled = true;
        ClearDeleteHistoryButton.Opacity = _session.DeleteHistory.Count > 0 ? 1 : 0.55;
        ManagedMemoryReadout.Text = $"{FormatManagedBytes(_session.ManagedContentBytes)}→{FormatManagedBytes(_session.ManagedContentBytesAfterClearingDeleteHistory)}";
    }

}
