using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EkEkEi.Graphics;

/// <summary>
/// One BMFont character. Pixel values are as in the .fnt file; UVs are pixel / page size, top-left origin (yak2d
/// textures are upright, so the original's GL v-flip is not ported).
/// </summary>
public sealed record Glyph(
    int Id,
    int X,
    int Y,
    int Width,
    int Height,
    int XOffset,
    int YOffset,
    int XAdvance,
    int Page)
{
    public float U0 => X / BitmapFont.PageSize;
    public float V0 => Y / BitmapFont.PageSize;
    public float U1 => (X + Width) / BitmapFont.PageSize;
    public float V1 => (Y + Height) / BitmapFont.PageSize;
}

/// <summary>
/// A BMFont text font (.fnt text + PNG pages), parsed as the original's loader does
/// (<c>legacy/altplayground.xyz/js/engine/font.js</c>; <c>e_game.js:18-23</c> lists the fonts, all with 256-px pages).
/// EkEkEi uses minstrel_28 (<c>assets/fonts/minstrel_28.fnt</c>, one page <c>minstrel_28_0.png</c>, scaleW/H 256).
/// </summary>
public sealed class BitmapFont
{
    /// <summary>Page width and height in pixels (<c>e_game.js:18-23</c> passes 256 for every font).</summary>
    public const float PageSize = 256f;

    /// <summary>Code point of the glyph drawn for characters the font lacks.</summary>
    public const int FallbackId = '#';

    private readonly Dictionary<int, Glyph> _glyphs;

    private BitmapFont(string name, float size, Dictionary<int, Glyph> glyphs)
    {
        Name = name;
        Size = size;
        _glyphs = glyphs;
        if (!glyphs.TryGetValue(FallbackId, out var fallback))
        {
            throw new FormatException($"font {name} has no '#' glyph for the missing-glyph fallback");
        }

        Fallback = fallback;
    }

    /// <summary>The JS font name, e.g. "minstrel_28"; also the prefix of its page texture names.</summary>
    public string Name { get; }

    /// <summary>The size the font was generated at (28 for minstrel_28).</summary>
    public float Size { get; }

    /// <summary>Glyphs keyed by integer code point.</summary>
    public IReadOnlyDictionary<int, Glyph> Glyphs => _glyphs;

    /// <summary>The '#' glyph (id 35), drawn and measured in place of a missing glyph.</summary>
    public Glyph Fallback { get; }

    /// <summary>Number of page textures: the "page id=" lines before "chars count=".</summary>
    public int PageCount { get; private init; }

    public bool TryGetGlyph(char c, [MaybeNullWhen(false)] out Glyph glyph) => _glyphs.TryGetValue(c, out glyph);

    /// <summary>Texture name of a page: "&lt;font&gt;_&lt;page&gt;".</summary>
    public string PageTextureName(int page) => Name + "_" + page.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses BMFont text: everything up to the line containing "chars count=" is ignored, then each "char " line is
    /// split on spaces and the id, x, y, width, height, xoffset, yoffset, xadvance and page tokens are read. Tolerates
    /// CRLF and runs of spaces; lineHeight, base and kerning are ignored, as in the JS. Glyphs are keyed by integer code
    /// point.
    /// </summary>
    public static BitmapFont Parse(string name, float size, string text)
    {
        var glyphs = new Dictionary<int, Glyph>();
        var inChars = false;
        var pages = 0;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (!inChars)
            {
                // Page count only, for the texture list.
                if (line.StartsWith("page ", StringComparison.Ordinal))
                {
                    pages++;
                }

                if (line.Contains("chars count=", StringComparison.Ordinal))
                {
                    inChars = true;
                }

                continue;
            }

            if (!line.StartsWith("char ", StringComparison.Ordinal))
            {
                continue;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = token.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                if (int.TryParse(token.AsSpan(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                {
                    fields[token.Substring(0, eq)] = value;
                }
            }

            int Get(string key) => fields.TryGetValue(key, out var v)
                ? v
                : throw new FormatException($"font {name}: char line without {key}=: {line}");

            var glyph = new Glyph(
                Get("id"),
                Get("x"),
                Get("y"),
                Get("width"),
                Get("height"),
                Get("xoffset"),
                Get("yoffset"),
                Get("xadvance"),
                Get("page"));
            glyphs[glyph.Id] = glyph;
        }

        return new BitmapFont(name, size, glyphs) { PageCount = pages };
    }

    /// <summary>Reads and parses a .fnt file (see <see cref="Parse"/>).</summary>
    public static BitmapFont Load(string name, float size, string path) => Parse(name, size, File.ReadAllText(path));
}
