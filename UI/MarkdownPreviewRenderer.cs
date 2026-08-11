using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using WpfMath.Controls;
using MarkdownBlock = Markdig.Syntax.Block;
using MarkdownTable = Markdig.Extensions.Tables.Table;
using MarkdownInline = Markdig.Syntax.Inlines.Inline;
using WpfBlock = System.Windows.Documents.Block;

namespace CanvasApp.Wpf.UI;

/// <summary>
/// Renders the Markdown source stored by a TextItem into native WPF document elements.
/// Raw HTML is intentionally disabled: a canvas card must remain an offline, native view.
/// </summary>
public static class MarkdownPreviewRenderer
{
    private static readonly Brush BodyBrush = CreateBrush(255, 184, 171, 175);
    private static readonly Brush HeadingBrush = CreateBrush(255, 205, 192, 197);
    private static readonly Brush MutedBrush = CreateBrush(255, 133, 123, 128);
    private static readonly Brush AccentBrush = CreateBrush(255, 166, 195, 211);
    private static readonly Brush CodeBrush = CreateBrush(255, 199, 188, 193);
    private static readonly Brush CodeBackgroundBrush = CreateBrush(210, 10, 12, 15);
    private static readonly Brush FormulaBrush = CreateBrush(255, 202, 189, 194);
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseMathematics()
        .DisableHtml()
        .Build();

    public static FlowDocumentScrollViewer CreatePreview(string markdownSource)
    {
        var document = new FlowDocument
        {
            Background = Brushes.Transparent,
            Foreground = BodyBrush,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            PagePadding = new Thickness(0),
            ColumnWidth = double.PositiveInfinity
        };

        try
        {
            var source = (markdownSource ?? string.Empty).Replace("\r\n", "\n");
            var markdown = Markdown.Parse(source, Pipeline);
            foreach (var block in markdown)
            {
                AddBlock(block, document.Blocks, 0);
            }

            if (document.Blocks.Count == 0)
            {
                document.Blocks.Add(CreatePlaceholderParagraph());
            }
        }
        catch
        {
            // A malformed Markdown or TeX fragment must never bring down the WPF shell.
            document.Blocks.Clear();
            document.Blocks.Add(CreateFallbackParagraph(markdownSource));
        }

        return new FlowDocumentScrollViewer
        {
            Document = document,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsToolBarVisible = false,
            Focusable = false
        };
    }

    private static void AddBlock(MarkdownBlock block, BlockCollection target, int nesting)
    {
        switch (block)
        {
            case HeadingBlock heading:
            {
                var size = heading.Level switch
                {
                    1 => 21,
                    2 => 17,
                    3 => 15,
                    _ => 13.5
                };
                var paragraph = CreateParagraph(
                    new Thickness(0, nesting == 0 ? 5 : 3, 0, heading.Level <= 2 ? 7 : 4),
                    size,
                    FontWeights.SemiBold,
                    HeadingBrush);
                AddInlines(paragraph.Inlines, heading.Inline);
                target.Add(paragraph);
                break;
            }

            case ParagraphBlock paragraphBlock:
            {
                var paragraph = CreateParagraph(
                    new Thickness(0, 0, 0, nesting == 0 ? 7 : 4),
                    13,
                    FontWeights.Normal,
                    BodyBrush);
                AddInlines(paragraph.Inlines, paragraphBlock.Inline);
                target.Add(paragraph);
                break;
            }

            case MathBlock mathBlock:
                target.Add(CreateMathBlock(ToText(mathBlock)));
                break;

            case FencedCodeBlock fencedCode:
                target.Add(CreateCodeBlock(ToText(fencedCode)));
                break;

            case CodeBlock codeBlock:
                target.Add(CreateCodeBlock(ToText(codeBlock)));
                break;

            case ListBlock listBlock:
                AddList(listBlock, target, nesting);
                break;

            case QuoteBlock quoteBlock:
            {
                var section = new Section
                {
                    Margin = new Thickness(10, 1, 0, 7),
                    Foreground = MutedBrush
                };
                foreach (var child in quoteBlock)
                {
                    AddBlock(child, section.Blocks, nesting + 1);
                }

                target.Add(section);
                break;
            }

            case MarkdownTable table:
                target.Add(CreateTable(table, nesting));
                break;

            case ThematicBreakBlock:
                target.Add(new BlockUIContainer(new Border
                {
                    Height = 1,
                    Margin = new Thickness(0, 5, 0, 10),
                    Background = CreateBrush(110, 151, 174, 188),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                }));
                break;

            case BlankLineBlock:
                break;

            case LeafBlock leaf when leaf.Inline is not null:
            {
                var paragraph = CreateParagraph(new Thickness(0, 0, 0, 5), 13, FontWeights.Normal, BodyBrush);
                AddInlines(paragraph.Inlines, leaf.Inline);
                target.Add(paragraph);
                break;
            }

            case ContainerBlock container:
            {
                foreach (var child in container)
                {
                    AddBlock(child, target, nesting + 1);
                }

                break;
            }
        }
    }

    private static void AddList(ListBlock source, BlockCollection target, int nesting)
    {
        var list = new System.Windows.Documents.List
        {
            MarkerStyle = source.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
            Margin = new Thickness(14 + (nesting * 8), 0, 0, 6),
            Padding = new Thickness(0)
        };

        if (source.IsOrdered)
        {
            if (int.TryParse(source.OrderedStart, out var startIndex))
            {
                list.StartIndex = startIndex;
            }
        }

        foreach (var child in source)
        {
            if (child is not ListItemBlock item)
            {
                continue;
            }

            var listItem = new ListItem
            {
                Margin = new Thickness(0, 0, 0, 3)
            };
            foreach (var itemBlock in item)
            {
                AddBlock(itemBlock, listItem.Blocks, nesting + 1);
            }

            list.ListItems.Add(listItem);
        }

        target.Add(list);
    }

    private static WpfBlock CreateMathBlock(string latex)
    {
        try
        {
            var formula = new FormulaControl
            {
                Formula = latex.Trim(),
                Foreground = FormulaBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 5)
            };
            return new BlockUIContainer(formula)
            {
                Margin = new Thickness(0, 2, 0, 5)
            };
        }
        catch
        {
            return CreateCodeBlock($"$${latex}$$");
        }
    }

    private static WpfBlock CreateCodeBlock(string code)
    {
        var text = new TextBlock
        {
            Text = code.TrimEnd('\r', '\n'),
            FontFamily = new FontFamily("Cascadia Mono"),
            FontSize = 12,
            Foreground = CodeBrush,
            TextWrapping = TextWrapping.Wrap
        };
        var border = new Border
        {
            Background = CodeBackgroundBrush,
            BorderBrush = CreateBrush(150, 117, 145, 163),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Child = text,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        return new BlockUIContainer(border)
        {
            Margin = new Thickness(0, 1, 0, 8)
        };
    }

    private static System.Windows.Documents.Table CreateTable(MarkdownTable source, int nesting)
    {
        var table = new System.Windows.Documents.Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 2, 0, 8),
            BorderBrush = CreateBrush(135, 126, 154, 170),
            BorderThickness = new Thickness(1)
        };
        var rows = new TableRowGroup();
        table.RowGroups.Add(rows);

        foreach (var sourceRow in source)
        {
            if (sourceRow is not Markdig.Extensions.Tables.TableRow row)
            {
                continue;
            }

            var targetRow = new System.Windows.Documents.TableRow();
            foreach (var sourceCell in row)
            {
                if (sourceCell is not Markdig.Extensions.Tables.TableCell cell)
                {
                    continue;
                }

                var targetCell = new System.Windows.Documents.TableCell
                {
                    Padding = new Thickness(8, 5, 8, 5),
                    BorderBrush = CreateBrush(110, 126, 154, 170),
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Background = row.IsHeader
                        ? CreateBrush(105, 81, 111, 132)
                        : Brushes.Transparent,
                    ColumnSpan = Math.Max(1, cell.ColumnSpan),
                    RowSpan = Math.Max(1, cell.RowSpan)
                };
                foreach (var cellBlock in cell)
                {
                    AddBlock(cellBlock, targetCell.Blocks, nesting + 1);
                }

                targetRow.Cells.Add(targetCell);
            }

            rows.Rows.Add(targetRow);
        }

        return table;
    }

    private static void AddInlines(InlineCollection target, ContainerInline? source)
    {
        if (source is null)
        {
            return;
        }

        foreach (var child in source)
        {
            AddInline(target, child);
        }
    }

    private static void AddInline(InlineCollection target, MarkdownInline inline)
    {
        switch (inline)
        {
            case MathInline math:
                AddMathInline(target, math.Content.ToString());
                break;

            case LiteralInline literal:
                target.Add(new Run(literal.Content.ToString())
                {
                    Foreground = BodyBrush
                });
                break;

            case CodeInline code:
                target.Add(new Span(new Run(code.Content.ToString())
                {
                    Foreground = CodeBrush,
                    FontFamily = new FontFamily("Cascadia Mono"),
                    FontSize = 12
                })
                {
                    Background = CodeBackgroundBrush
                });
                break;

            case EmphasisInline emphasis:
                AddEmphasis(target, emphasis);
                break;

            case LinkInline link when link.IsImage:
                AddImageOrAltText(target, link);
                break;

            case LinkInline link:
            {
                var hyperlink = new Hyperlink
                {
                    Foreground = AccentBrush,
                    TextDecorations = TextDecorations.Underline,
                    ToolTip = link.Url
                };
                AddInlines(hyperlink.Inlines, link);
                target.Add(hyperlink);
                break;
            }

            case AutolinkInline autolink:
                target.Add(new Run(autolink.Url)
                {
                    Foreground = AccentBrush,
                    TextDecorations = TextDecorations.Underline
                });
                break;

            case LineBreakInline:
                target.Add(new LineBreak());
                break;

            case HtmlEntityInline entity:
                target.Add(new Run(entity.Transcoded.ToString())
                {
                    Foreground = BodyBrush
                });
                break;

            case HtmlInline html:
                target.Add(new Run(html.Tag)
                {
                    Foreground = MutedBrush
                });
                break;

            case TaskList task:
                target.Add(new Run(task.Checked ? "☑ " : "☐ ")
                {
                    Foreground = task.Checked ? AccentBrush : MutedBrush
                });
                break;

            case ContainerInline nested:
            {
                var span = new Span();
                AddInlines(span.Inlines, nested);
                target.Add(span);
                break;
            }

            default:
                target.Add(new Run(inline.ToString())
                {
                    Foreground = BodyBrush
                });
                break;
        }
    }

    private static void AddMathInline(InlineCollection target, string latex)
    {
        try
        {
            var formula = new FormulaControl
            {
                Formula = latex.Trim(),
                Foreground = FormulaBrush,
                Margin = new Thickness(1, 0, 1, 0)
            };
            target.Add(new InlineUIContainer(formula));
        }
        catch
        {
            target.Add(new Run($"${latex}$")
            {
                Foreground = MutedBrush,
                FontFamily = new FontFamily("Cascadia Mono")
            });
        }
    }

    private static void AddEmphasis(InlineCollection target, EmphasisInline source)
    {
        var span = new Span();
        switch (source.DelimiterChar)
        {
            case '~' when source.DelimiterCount >= 2:
                span.TextDecorations = TextDecorations.Strikethrough;
                break;
            case '^':
                span.BaselineAlignment = BaselineAlignment.Superscript;
                span.FontSize = 11;
                break;
            case '~':
                span.BaselineAlignment = BaselineAlignment.Subscript;
                span.FontSize = 11;
                break;
            case '=' when source.DelimiterCount >= 2:
                span.Background = CreateBrush(175, 113, 93, 44);
                break;
            case '+' when source.DelimiterCount >= 2:
                span.TextDecorations = TextDecorations.Underline;
                break;
            case '_':
            case '*':
                if (source.DelimiterCount >= 2)
                {
                    span.FontWeight = FontWeights.SemiBold;
                }
                if (source.DelimiterCount % 2 == 1)
                {
                    span.FontStyle = FontStyles.Italic;
                }
                break;
        }

        AddInlines(span.Inlines, source);
        target.Add(span);
    }

    private static void AddImageOrAltText(InlineCollection target, LinkInline link)
    {
        var image = TryCreateLocalImage(link.Url);
        if (image is not null)
        {
            target.Add(new InlineUIContainer(image));
            return;
        }

        target.Add(new Run($"[image: {GetInlineText(link)}]")
        {
            Foreground = MutedBrush,
            FontStyle = FontStyles.Italic
        });
    }

    private static Image? TryCreateLocalImage(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        string? path = null;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            path = uri.LocalPath;
        }
        else if (Path.IsPathRooted(url))
        {
            path = url;
        }

        if (path is null || !File.Exists(path))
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
            return new Image
            {
                Source = bitmap,
                MaxHeight = 180,
                MaxWidth = 420,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(2, 2, 2, 2)
            };
        }
        catch
        {
            return null;
        }
    }

    private static string GetInlineText(ContainerInline source)
    {
        var text = new System.Text.StringBuilder();
        foreach (var child in source)
        {
            switch (child)
            {
                case LiteralInline literal:
                    text.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    text.Append(code.Content.ToString());
                    break;
                case ContainerInline nested:
                    text.Append(GetInlineText(nested));
                    break;
            }
        }

        return text.Length == 0 ? "unavailable" : text.ToString();
    }

    private static Paragraph CreateParagraph(Thickness margin, double fontSize, FontWeight weight, Brush foreground)
    {
        return new Paragraph
        {
            Margin = margin,
            FontSize = fontSize,
            FontWeight = weight,
            Foreground = foreground
        };
    }

    private static Paragraph CreatePlaceholderParagraph()
    {
        return new Paragraph(new Run("Double-click to edit")
        {
            Foreground = MutedBrush,
            FontStyle = FontStyles.Italic
        })
        {
            Margin = new Thickness(0),
            FontSize = 13
        };
    }

    private static Paragraph CreateFallbackParagraph(string? source)
    {
        return new Paragraph(new Run(source ?? string.Empty)
        {
            Foreground = BodyBrush
        })
        {
            Margin = new Thickness(0),
            FontSize = 13
        };
    }

    private static string ToText(LeafBlock block)
    {
        return block.Lines.ToString();
    }

    private static SolidColorBrush CreateBrush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }
}
