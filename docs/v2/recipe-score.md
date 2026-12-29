# v2 - Recipe Score and Kitchen Score

**Related code:** `Application/Services/RecipeScore.cs`, `SharedComponents/Pages/Home.razor`, `SharedComponents/Pages/Recipes/RecipeView.razor`  
**Tests:** `Application.Tests/RecipeScoreTests.cs`

The Home page opens with a **kitchen score**: one number for the whole collection, with a level to climb. Every recipe also has its own **recipe score**. Both are calculated on the fly from the recipes already loaded. Nothing is stored, so there is no database change, and the same code runs in the web app (server recipes) and the MAUI app (phone recipes).

---

## Recipe score

```
score = round( (ingredients + steps) x (1 + words / 100) )
```

- **ingredients** is the number of ingredient lines, and **steps** is the number of steps.
- **words** counts the words in the recipe name, description, each ingredient line (name, unit, modifier, and one for a quantity above zero) and each step. The `#` and `@` markers are not part of a word, and symbols on their own do not count.
- There is **no maximum**. More ingredients, more steps and more to read all push the score up, and a recipe with 100 words has double the item count.

Example: a recipe with 8 ingredients, 6 steps and 150 words scores `14 x 2.5 = 35`.

### Recipe tiers
A badge name and colour for each score range. It shows on the recipe view, next to the recipe in the Home page's recent list, and beside the top recipes.

| Score | Tier |
|---|---|
| under 20 | Quick bite |
| 20 to 49 | Everyday |
| 50 to 99 | Hearty |
| 100 to 199 | Feast |
| 200 and up | Showstopper |

---

## Kitchen score (global)

The **sum of every recipe's score**. The Home card also shows:

| Item | Meaning |
|---|---|
| Level and level number | See below |
| Progress bar and points to go | How far the score is toward the next level |
| Average score | Kitchen score divided by the number of recipes, to one decimal place |
| Ingredients used | Distinct ingredient names used in at least one recipe (ignoring case and spaces). The existing stats row still shows the total ingredients in the registry |
| Steps | Total steps across all recipes |
| Words | Total words counted for scoring |
| Top scoring recipes | The three highest recipe scores, linking to the recipes |

### Levels
Levels start at these kitchen scores:

| Starts at | Level |
|---|---|
| 0 | Kitchen Newcomer |
| 40 | Home Cook |
| 120 | Recipe Collector |
| 300 | Sous Chef |
| 700 | Head Chef |
| 1,500 | Master Chef |
| 3,500 | Culinary Legend |
| 8,000 | Grand Gourmet |

After Grand Gourmet there is no ceiling: a new level starts every 5,000 points, named Grand Gourmet II, III, IV and so on (Roman numerals).

---

## Changing the formula

The formula, tiers and levels all live in `RecipeScore`. `WordsPerMultiplier` (100) sets how fast words raise the score, `TierFor` holds the tiers, and the `Levels` table and `BeyondStep` hold the levels. The Home page and recipe view only display what `RecipeScore` returns, and the tests in `RecipeScoreTests.cs` pin the current numbers, so change those together.

Because the score is calculated from the current recipes each time, changing the formula changes every score at once. No data needs migrating.