# v2 - Recipe Formats

**Related code:** `Application/Services/RecipeTextParser.cs`, `Application/Services/RecipeTextParser.Formats.cs`, `Application.Tests/RecipeFormatTests.cs`

Home recipes are written in a small number of layouts. The text parser (used for pasted text and photo text, see [Photo Import](./photo-import.md)) recognises the layout of each section and reads the text with it, instead of expecting one fixed shape. The result is still a best guess that the user corrects in the import editor.

The parser is `RecipeTextParser` (a `partial` class). `RecipeTextParser.cs` holds the section split, line reading and step joining. `RecipeTextParser.Formats.cs` holds the layout rules described here.

---

## Whole-page layouts

| Layout | Looks like | How it is read |
|---|---|---|
| **Sectioned** (the generic recipe) | Title, `Ingredients` list, `Directions` steps | Headings split the text. Heading variants: `Ingredient List`, `You will need`, `Cooking Instructions`, `Method`, `Preparation Method` and so on |
| **List, then steps** | Title, quantity lines, then steps, with no headings | The first ingredient line starts the list. Lines before it are the description and lines after the list are the steps |
| **Mixed in** | Ingredient lines scattered between steps (`2 cups flour` / `Mix the flour.` / `1 cup milk` / `Whisk in the milk.`) | Quantity lines are ingredients wherever they are (short ones only, 8 words or fewer, once steps have started). Other lines stay the steps, in order |
| **Steps only** (ingredients inside the steps) | Title, then steps such as `Whisk 2 cups flour and 1 tsp salt` | There is no ingredient list, so ingredients are read out of the step text (see below). Each step keeps its own quantities, and the ingredient word gets the `#` marker |

A heading with its content on the same line (`Ingredients: 2 cups flour, 1 tsp salt` or `Directions: Mix. Bake.`) is split into a heading and its content.

If an `Ingredients` list is followed by a long sentence (8 words or more, ending with a full stop) that does not look like an ingredient, the list ends there and the steps start, even without a `Directions` heading.

---

## Header: title, author, details, introduction

| Format | Example | Result |
|---|---|---|
| Marked title | `# Lemon Cake` (large or bold text) | Title |
| Plain first line | `Lemon Cake` | Title (capitals become title case) |
| Byline | `By Jane Smith`, `From the kitchen of Grandma`, `Adapted from ...`, `Recipe by ...`, `Source: ...`, `Author: ...` | Description. Never the title |
| Details line | `Serves 4`, `Makes 12`, `4 servings`, `Prep: 10 min \| Cook: 20 min`, `Total time 1 hour`, `Difficulty: easy` | Description. Never the title and never an ingredient, even when it starts with a number |
| Introduction | A sentence or paragraph before the ingredients | Description |

`By` only counts as a byline when the next word starts with a capital letter, so a step such as `By hand, mix...` is left alone.

---

## Ingredients

| Format | Example | How it is read |
|---|---|---|
| Quantity first (the usual list) | `2 cups flour` | As before: number, number word or portion, then unit, name and modifier |
| Quantity last | `Flour - 2 cups`, `Sugar: 1 cup`, `Butter .... 100 g`, `Egg - 1` | Rewritten as `2 cups Flour`. Under an `Ingredients` heading every such line counts. Without headings it must be a run of 3 or more lines, so a step such as `Bake - 20 minutes` is not rewritten |
| Two columns | Quantities `2 cups / 1 tsp / 1` followed by names `flour / salt / egg` (or names first, then quantities) | The item at the same position in each block is joined: `2 cups flour`, `1 tsp salt`, `1 egg`. Needs 2 or more rows under a heading, 3 or more without |
| One running line | `3 cups flour, 1 tsp salt, 1 packet yeast and 1 1/4 cups water` | Split at semicolons, else commas (not inside brackets), and at `and` before a quantity. A piece without a quantity is kept with the one before it (`flour, sifted` stays one ingredient) |
| Plain names | `bread, butter, jam` | 3 or more short pieces with no digits, under an `Ingredients` heading, become one ingredient each |
| Groups | `For the sauce:` | The label is skipped (unchanged) |
| Written in the steps | No list at all | See below |

### Ingredients written in the steps

When the ingredient list comes out empty, each step is searched for quantity phrases:

- A quantity (`2`, `1 1/2`, `¼`, `one`, `half`, or `a`/`an` before a unit), an optional unit, and the words after it up to a stop word (`and`, `with`, `into`, `until`, a cooking verb, a comma or a full stop). `Whisk 2 cups flour and 1 tsp salt` gives `2 cups flour` and `1 tsp salt`.
- Ranges use the lower number (`1 to 2 tbsp`). `a cup of flour` is 1 cup.
- Describing words at either end of the name (`finely chopped`, `minced`, `melted`) move to the modifier: `3 cloves garlic, minced` gives the ingredient `Garlic`, 3 cloves, modifier `minced`.
- Skipped: times (`20 minutes`), temperatures (`350 degrees`, `350°F`), sizes (`9 inch pan`, `9 x 13`), counts of pieces (`8 pieces`), equipment (`2 large bowls`), and things made during the recipe (`1/4 cup batter`, `dough`, `mixture`).
- The same ingredient in several steps becomes one row. Same unit: the quantities are added. Different units: the first row stays and the other is added to its modifier (`plus 2 tbsp`). This merge applies to every layout, so the same ingredient in two groups (`For the sauce` and `For the base`) is also one row.

The steps keep their quantities. Marking with `#` then runs as usual, giving `Whisk 2 cups #flour and 1 tsp #salt`.

---

## Steps

| Format | Example | How it is read |
|---|---|---|
| Numbered | `1.`, `2)`, `Step 3` | Each number starts a step. Other lines continue the step (unchanged) |
| Bulleted | `- Toast the bread` | Every bullet starts a step. Bullets are no longer lost |
| Paragraphs | Steps separated by blank lines | A blank line starts a new step when the step before it ended with a full stop, `!` or `?`. A blank line after an unfinished line (a paragraph broken by the page) does not |
| One per line | Unnumbered lines | Unchanged: a line continues the previous step unless that step ended with a full stop and the line starts with a capital |
| One paragraph of sentences | `Preheat the oven. Mix the flour. Bake for 20 min.` | When there are 2 steps or fewer, and no numbering, a step with 3 or more sentences is split into one step per sentence. A sentence starting with `It`, `This`, `That`, `They`, `These`, `Those` or `You` stays with the one before it. `tbsp.`, `tsp.`, `oz.`, `lb.` and single letters do not end a sentence |
| Stages | A bold or `##` heading between steps | Unchanged: the heading is put in front of the next step |

---

## Limits

- The layouts are guesses from the shape of the text. A real recipe that mixes layouts (for example a two-column list with a running paragraph under it) is read by whichever rule matches first. The import editor is where mistakes are fixed.
- Ingredient extraction from steps needs a quantity. `Add butter` with no amount gives no ingredient.
- A paragraph split into sentences cannot tell a one-sentence-per-step recipe from one with two-sentence steps. Numbering or blank lines between steps prevent the split.
- The photo reader does not yet use bullets or columns by position. Two-column lists are handled only when the OCR engine reads one column after the other.
- The layout rules were tested on typed text only. They have not been tried on real OCR output from a phone.

## Tests

`Application.Tests/RecipeFormatTests.cs` has one test per layout above: bylines and details lines, running ingredient lines, quantity last, two columns (both orders, with and without headings), plain names, steps ending the list, ingredients read from steps (including skipped times, temperatures and equipment, and merging), bulleted, paragraph and sentence steps, abbreviations, mixed-in ingredients and heading variants.
