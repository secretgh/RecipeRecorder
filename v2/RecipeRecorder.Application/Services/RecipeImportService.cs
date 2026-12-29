using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Services;

/// <summary>
/// Fetches a recipe web page, looks for Schema.org Recipe structured data
/// (JSON-LD inside a &lt;script type="application/ld+json"&gt; tag), and maps it
/// to a <see cref="RecipeDto"/>.
///
/// Falls back to returning the visible page text when no structured data is
/// found, so the client can pre-fill the manual paste box.
/// </summary>
public class RecipeImportService : IRecipeImportService
{
    private readonly HttpClient _http;

    public RecipeImportService(HttpClient http)
    {
        _http = http;
    }

    public async Task<ImportedRecipeResult> ImportFromUrlAsync(string url, CancellationToken ct = default)
    {
        var result = new ImportedRecipeResult { SourceUrl = url };

        // ── 1. Fetch ──────────────────────────────────────────────────────────
        string html;
        try
        {
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                result.FetchError = $"The page returned HTTP {(int)response.StatusCode} {response.StatusCode}.";
                return result;
            }
            html = await response.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex)
        {
            result.FetchError = $"Could not reach the page: {ex.Message}";
            return result;
        }

        // ── 2. Try Schema.org JSON-LD ─────────────────────────────────────────
        var jsonLdBlocks = ExtractJsonLdBlocks(html);
        foreach (var block in jsonLdBlocks)
        {
            var recipe = TryParseSchemaOrgRecipe(block, result.ParseWarnings);
            if (recipe != null)
            {
                result.Recipe   = recipe;
                result.IsPartial = result.ParseWarnings.Count > 0;
                return result;
            }
        }

        // ── 3. Fallback — return cleaned visible text ─────────────────────────
        result.ParseWarnings.Add("No Schema.org Recipe data found on this page. The raw page text has been extracted — paste and edit it manually.");
        result.FallbackText = ExtractVisibleText(html);
        return result;
    }

    // ── Extraction helpers ────────────────────────────────────────────────────

    /// <summary>Returns all JSON-LD script block contents from the HTML.</summary>
    private static List<string> ExtractJsonLdBlocks(string html)
    {
        var results = new List<string>();
        // Match <script type="application/ld+json">...</script> (case-insensitive, dotall)
        var matches = Regex.Matches(
            html,
            @"<script[^>]*type\s*=\s*[""']application/ld\+json[""'][^>]*>([\s\S]*?)</script>",
            RegexOptions.IgnoreCase);

        foreach (Match m in matches)
            results.Add(m.Groups[1].Value.Trim());

        return results;
    }

    /// <summary>
    /// Attempts to find a Schema.org Recipe object in a JSON-LD block.
    /// The block may be a single object or a @graph array.
    /// Returns null if no Recipe is found.
    /// </summary>
    private static RecipeDto? TryParseSchemaOrgRecipe(string json, List<string> warnings)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            // Look for Recipe directly or inside a @graph array
            JsonElement? recipeEl = FindRecipeElement(root);
            if (recipeEl == null) return null;

            return MapSchemaOrgToDto(recipeEl.Value, warnings);
        }
        catch
        {
            return null;
        }
    }

    private static JsonElement? FindRecipeElement(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Object)
        {
            if (IsRecipeType(el)) return el;

            // Check @graph
            if (el.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in graph.EnumerateArray())
                    if (IsRecipeType(item)) return item;
            }
        }
        else if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                var found = FindRecipeElement(item);
                if (found != null) return found;
            }
        }

        return null;
    }

    private static bool IsRecipeType(JsonElement el)
    {
        if (!el.TryGetProperty("@type", out var typeEl)) return false;

        // @type can be a string or array of strings
        if (typeEl.ValueKind == JsonValueKind.String)
            return typeEl.GetString()?.Contains("Recipe", StringComparison.OrdinalIgnoreCase) == true;

        if (typeEl.ValueKind == JsonValueKind.Array)
            return typeEl.EnumerateArray().Any(t =>
                t.GetString()?.Contains("Recipe", StringComparison.OrdinalIgnoreCase) == true);

        return false;
    }

    // ── Schema.org → RecipeDto mapping ───────────────────────────────────────

    private static RecipeDto MapSchemaOrgToDto(JsonElement el, List<string> warnings)
    {
        var dto = new RecipeDto();

        // Name
        dto.RecipeName = GetString(el, "name") ?? GetString(el, "headline") ?? "Imported Recipe";

        // Description
        dto.RecipeDesc = StripHtml(GetString(el, "description"));

        // Keywords → tags
        var keywords = GetString(el, "keywords");
        if (!string.IsNullOrWhiteSpace(keywords))
        {
            dto.Tags = keywords
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(k => k.Trim().ToLowerInvariant())
                .Where(k => k.Length > 0)
                .Select(k => new RecipeTagDto { Tag = k })
                .ToList();
        }

        // recipeCategory (may supplement tags)
        var category = GetString(el, "recipeCategory");
        if (!string.IsNullOrWhiteSpace(category))
        {
            var catTag = category.Trim().ToLowerInvariant();
            if (!dto.Tags.Any(t => t.Tag == catTag))
                dto.Tags.Add(new RecipeTagDto { Tag = catTag });
        }

        // recipeIngredient → list of strings, we parse quantity + unit + name
        if (el.TryGetProperty("recipeIngredient", out var ingArr) && ingArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var ingEl in ingArr.EnumerateArray())
            {
                var raw = ingEl.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(raw)) continue;

                var parsed = ParseIngredientLine(raw);
                if (parsed == null)
                {
                    warnings.Add($"Could not parse ingredient quantity from: \"{raw}\" — added with quantity 1.");
                    dto.Ingredients.Add(new RecipeIngredientDto
                    {
                        Quantity    = 1,
                        QuantityDesc = null,
                        Ingredient  = new IngredientDto { IngredientName = raw }
                    });
                }
                else
                {
                    dto.Ingredients.Add(parsed);
                }
            }
        }

        // recipeInstructions — can be a string, array of strings, or array of HowToStep objects
        if (el.TryGetProperty("recipeInstructions", out var instrEl))
        {
            var steps = ExtractInstructions(instrEl);
            dto.Steps = steps
                .Select((text, i) => new RecipeStepDto { Instruction = StripHtml(text) ?? string.Empty })
                .Where(s => !string.IsNullOrWhiteSpace(s.Instruction))
                .ToList();
        }

        if (!dto.Steps.Any())
            warnings.Add("No recipe steps were found in the structured data.");

        return dto;
    }

    private static List<string> ExtractInstructions(JsonElement el)
    {
        var steps = new List<string>();

        if (el.ValueKind == JsonValueKind.String)
        {
            // Single block of text — split on newlines or numbered markers
            var text = el.GetString() ?? string.Empty;
            steps.AddRange(SplitIntoSteps(text));
        }
        else if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var t = item.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(t)) steps.Add(t);
                }
                else if (item.ValueKind == JsonValueKind.Object)
                {
                    // HowToStep: { @type: "HowToStep", text: "..." }
                    // Also handle HowToSection which contains itemListElement
                    var type = GetString(item, "@type") ?? "";
                    if (type.Contains("HowToSection", StringComparison.OrdinalIgnoreCase))
                    {
                        if (item.TryGetProperty("itemListElement", out var subList))
                            steps.AddRange(ExtractInstructions(subList));
                    }
                    else
                    {
                        var text = GetString(item, "text") ?? GetString(item, "name") ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(text)) steps.Add(text.Trim());
                    }
                }
            }
        }

        return steps;
    }

    // ── Ingredient line parser ────────────────────────────────────────────────
    // Handles patterns like:
    //   "2 cups flour"           → qty=2, unit="cups", name="flour"
    //   "1/2 tsp salt"           → qty=0.5, unit="tsp", name="salt"
    //   "3 large eggs"           → qty=3, unit=null, name="large eggs"
    //   "salt to taste"          → qty=1, unit=null, name="salt to taste"

    private static readonly string[] KnownUnits =
    {
        "cups", "cup", "tablespoons", "tablespoon", "tbsp", "tbsps",
        "teaspoons", "teaspoon", "tsp", "tsps",
        "ounces", "ounce", "oz",
        "pounds", "pound", "lb", "lbs",
        "grams", "gram", "g",
        "kilograms", "kilogram", "kg",
        "milliliters", "milliliter", "ml",
        "liters", "liter", "l",
        "pinch", "pinches", "dash", "dashes",
        "cloves", "clove", "slices", "slice",
        "cans", "can", "stalks", "stalk", "sprigs", "sprig",
        "handful", "handfuls", "knob", "splash", "bunch", "bunches", "stick", "sticks",
        "packet", "packets", "package", "packages", "jar", "jars", "bottle", "bottles", "drop", "drops",
        "large", "medium", "small", "whole"
    };

    /// <summary>Parses a line such as "2 cups flour" into quantity, unit and name. Null when it has no leading quantity.</summary>
    public static RecipeIngredientDto? ParseIngredientLine(string raw)
    {
        // Normalise fractions like ½ ⅓ ¾ → decimal equivalents
        var text = NormaliseFractions(raw.Trim());

        // Pattern: optional number (int or decimal or fraction like 1/2), optional unit, rest is name+modifier
        var m = Regex.Match(text,
            @"^(?<qty>\d+(?:[./]\d+)?(?:\s+\d+/\d+)?)\s*(?:(?<unit>" +
            string.Join("|", KnownUnits.Select(Regex.Escape)) +
            @")\b\.?)?\s*(?<name>.+)$",
            RegexOptions.IgnoreCase);

        if (!m.Success) return null;

        var qtyStr  = m.Groups["qty"].Value.Trim();
        var unit    = m.Groups["unit"].Value.Trim();
        var name    = m.Groups["name"].Value.Trim();

        if (!TryParseQuantity(qtyStr, out double qty)) return null;
        if (string.IsNullOrWhiteSpace(name)) return null;

        return new RecipeIngredientDto
        {
            Quantity     = qty,
            QuantityDesc = string.IsNullOrWhiteSpace(unit) ? null : unit.ToLowerInvariant(),
            Ingredient   = new IngredientDto { IngredientName = CapitaliseFirst(name) }
        };
    }

    private static bool TryParseQuantity(string s, out double result)
    {
        // Handle "1/2", "3/4" etc.
        var fracMatch = Regex.Match(s, @"^(?<w>\d+)?\s*(?<n>\d+)/(?<d>\d+)$");
        if (fracMatch.Success)
        {
            double whole = fracMatch.Groups["w"].Success ? double.Parse(fracMatch.Groups["w"].Value) : 0;
            double num   = double.Parse(fracMatch.Groups["n"].Value);
            double den   = double.Parse(fracMatch.Groups["d"].Value);
            result = whole + num / den;
            return den != 0;
        }

        return double.TryParse(s, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out result);
    }

    private static string NormaliseFractions(string s) =>
        s.Replace("½", "1/2").Replace("⅓", "1/3").Replace("⅔", "2/3")
         .Replace("¼", "1/4").Replace("¾", "3/4").Replace("⅛", "1/8")
         .Replace("⅜", "3/8").Replace("⅝", "5/8").Replace("⅞", "7/8");

    // ── Fallback: extract visible text ───────────────────────────────────────

    private static string ExtractVisibleText(string html)
    {
        // Remove script/style blocks, then strip all remaining tags
        var noScript = Regex.Replace(html, @"<(script|style)[^>]*>[\s\S]*?</(script|style)>", "", RegexOptions.IgnoreCase);
        var noTags   = Regex.Replace(noScript, @"<[^>]+>", " ");
        // Collapse whitespace
        var cleaned  = Regex.Replace(WebUtility.HtmlDecode(noTags), @"\s{2,}", "\n").Trim();
        // Cap at 8 000 chars so we don't flood the textarea
        return cleaned.Length > 8_000 ? cleaned[..8_000] + "\n\n[text truncated]" : cleaned;
    }

    // ── Utilities ─────────────────────────────────────────────────────────────

    private static string? GetString(JsonElement el, string property)
    {
        if (el.TryGetProperty(property, out var val))
        {
            if (val.ValueKind == JsonValueKind.String) return val.GetString();
            // Some sites wrap scalars in single-element arrays
            if (val.ValueKind == JsonValueKind.Array && val.GetArrayLength() > 0)
                return val[0].GetString();
        }
        return null;
    }

    private static string? StripHtml(string? s)
    {
        if (s == null) return null;
        return WebUtility.HtmlDecode(Regex.Replace(s, @"<[^>]+>", " ").Trim());
    }

    private static string CapitaliseFirst(string s) =>
        string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static List<string> SplitIntoSteps(string text)
    {
        // Try to split on numbered markers (1. 2. etc.) or newlines
        var numbered = Regex.Split(text, @"\d+\.\s+");
        if (numbered.Length > 2)
            return numbered.Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

        return text.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();
    }
}
