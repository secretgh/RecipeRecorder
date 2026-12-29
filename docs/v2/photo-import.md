# v2 - Recipe Photo Import

**Related code:**
`Application/Interfaces/IPhotoTextRecognizer.cs`, `Application/Services/RecipeTextParser.cs`,
`SharedComponents/Pages/Recipes/RecipeImport.razor`, `SharedComponents/Services/WebPhotoTextRecognizer.cs`,
`Web/wwwroot/js/recipeOcr.js`, `Web/wwwroot/index.html`,
`Maui/MauiPhotoCapture.cs`, `Maui/Platforms/Android/AndroidPhotoTextRecognizer.cs`, `Maui/Platforms/Windows/WindowsPhotoTextRecognizer.cs`,
`Maui/MauiProgram.cs`, `Maui/RecipeRecorder.Maui.csproj`, `Maui/Platforms/Android/AndroidManifest.xml`

The import page can read a photo of a recipe (a cookbook page, a card, a printout). The photo is turned into text by a free OCR engine on the device, the text is split into title, ingredients and steps, and you review and correct the result in the normal import editor before saving. Photos are not stored anywhere.

---

## Flow

```
photo(s)  ──►  IPhotoTextRecognizer (OCR)  ──►  OcrCleanup  ──►  review card per photo (edit text, tap suggestions)  ──►  text appended to the paste box
                                                       │  (you can edit it)
                                              Parse & Edit
                                                       ▼
                                          RecipeTextParser  ──►  RecipeWizardStep2 editor  ──►  Save
```

On the import page (`/recipes/import`):

0. The page opens with three equal tabs: **Web link**, **Photo** (only when the host has an `IPhotoTextRecognizer`) and **Paste text**. The tab can be chosen with the `mode` query value (`/recipes/import?mode=url`, `?mode=photo`, `?mode=text`). The **Add Recipe** button on Home and Recipes, and the Home Quick Actions, link to these.
1. Pick **Photo** or **Paste text** (both go to the same screen; the photo card shows on the Photo tab).
2. In the **Read a recipe photo** card, add one or more photos. Each photo gets its own **review card** (see below). Press **Add to recipe text** on a card to append its text to the Recipe Text box, separated by a blank line. For a recipe on several pages, add each page in order.
3. When text is added and the name box is empty, it is filled with the title found in the text.
4. Fix any recognition mistakes in the box, then press **Parse & Edit**. The editor opens as it does for a URL import.

The card only appears when the host registers an `IPhotoTextRecognizer`. Both hosts do.

---

## OCR engines (all free, no key, no account)

| Host | How photos are taken | Engine | Notes |
|---|---|---|---|
| MAUI Android | **Take photo** (camera) and **Choose photo** (gallery) through `MediaPicker` | Google ML Kit text recognition (`Xamarin.Google.MLKit.TextRecognition` 116.0.1.9) | Runs on the phone and works offline. The Latin-script model is bundled in the app, which adds roughly 10 MB to the package. Camera orientation (EXIF) is respected |
| MAUI Windows | Same buttons. Camera needs the `webcam` capability, which was added to `Package.appxmanifest` | `Windows.Media.Ocr` | Built into Windows. Uses your profile languages (falls back to en-US). Large images are scaled to the engine's maximum size |
| Blazor web | A file input (`accept="image/*"`, multiple). On phone browsers this offers the camera or gallery | Tesseract.js 5, English, in the browser | The engine and language data (a few MB) download from the jsDelivr CDN the first time, so the first photo is slow and needs internet. Images are shrunk to 2000 px on the longest side before reading |

iOS and Mac Catalyst have no recognizer registered, so the photo card is hidden there. Adding one (Apple Vision) is a small separate class; see the iOS note below.

### Interfaces
**File:** `Application/Interfaces/IPhotoTextRecognizer.cs`

| Type | Members |
|---|---|
| `IPhotoTextRecognizer` | `RecognizeAsync(byte[] image, string? contentType, CancellationToken)` returns a `PhotoTextResult`. Never throws; failures are in `Error` |
| `PhotoTextResult` | `Text`, `Error`, `Success`, `Ok(text)`, `Fail(error)` |
| `IPhotoCapture` (MAUI only) | `IsCameraAvailable`, `TakePhotoAsync()`, `PickPhotosAsync()` |

The import page asks for both with `IServiceProvider.GetService`. If `IPhotoCapture` is registered (MAUI) it shows **Take photo** and **Choose photo**. Otherwise it shows the file input. The MAUI 9.0 gallery picker returns one photo at a time, so `PickPhotosAsync` returns zero or one photo; press the button again to add another page.

### MAUI registration (`MauiProgram.cs`)
```csharp
builder.Services.AddSingleton<IPhotoCapture, MauiPhotoCapture>();
#if ANDROID
builder.Services.AddSingleton<IPhotoTextRecognizer, AndroidPhotoTextRecognizer>();
#elif WINDOWS
builder.Services.AddSingleton<IPhotoTextRecognizer, WindowsPhotoTextRecognizer>();
#endif
```

### Permissions
- **Android** (`AndroidManifest.xml`): `CAMERA`, `uses-feature camera required=false` (the app still installs on devices without a camera), and a `queries` entry for `android.media.action.IMAGE_CAPTURE`, which `MediaPicker` needs on Android 11 and later. MAUI asks the user for camera permission the first time.
- **Windows** (`Package.appxmanifest`): `webcam` device capability.

### Web registration
`Web/Program.cs` registers `WebPhotoTextRecognizer` (SharedComponents). It passes the image to `window.recipeOcr.recognize` (`Web/wwwroot/js/recipeOcr.js`) as a `DotNetStreamReference`. `index.html` loads `tesseract.js@5` from the CDN before the script.

---

## Checking the text before it is added

OCR can miss letters or cut words short (for example `flou`, `tablespo`, `minuts`). The text is never added straight to the recipe text. Each photo opens a review card with:

- **The photo**, shown small (**Show photo** / **Hide photo**), so you can compare it with the text. A thumbnail of at most 900 px is made in the browser (`recipePaste.thumbnail`) and released when the card is closed.
- **An editable text box** with everything the engine read. Fix words, delete junk lines, or add a `# ` in front of the title line.
- **Possible mistakes**, as buttons such as `flou → flour`. Tap one to fix that word everywhere in the text, or **Fix all**. Nothing is changed without a tap. The words are checked again when you leave the text box.
- **Add to recipe text**, **Discard**, and **Add all photos** when several are waiting.

### What is fixed automatically (`OcrCleanup`)
Only mistakes that can be corrected with certainty:
- A word split by a hyphen at the end of a line (`ingre-` + `dients` becomes `ingredients`). A real hyphenated word such as `well-known` is not touched.
- Ligature characters (`ﬁ`, `ﬂ`) and curly quotes become plain letters and quotes, and soft hyphens and zero-width spaces are removed.
- A lowercase `l` or capital `I` standing in for `1` in a fraction or quantity (`l/2 cup`, `1 l/2 cups`, `l cup sugar`).
- The letter `O` standing in for `0` next to digits (`1O minutes`, `35O degrees`).

### What is suggested (`RecipeWordChecker`)
A word is suggested only when it is not a known word and there is a close match among known words, so unusual names such as `Zelda` or `Kalamazoo` are left alone. Known words are a built-in list of about 600 recipe words (`CookingVocabulary`: units, cooking verbs, equipment, common ingredients, quantities) plus **your own ingredient names** (read from the ingredient list, so a word like `harissa` is recognised once you have used it).

| Case | Rule | Example |
|---|---|---|
| Cut short | The word is the start of exactly one known word (4 letters or more) | `tablespo` → `tablespoon`, `flou` → `flour` |
| Misread | Same first letter, within one letter of a known word or its plural/-ed/-ing form (two letters for words of 8 or more). If several match, the one sharing the longest start and the same ending wins. A real tie gives no suggestion | `minuts` → `minutes`, `sugor` → `sugar` |

Plurals and endings of known words (`tomatoes`, `simmered`, `stirring`) count as known. The suggestion keeps the case of the word (`Flou` → `Flour`, `FLOU` → `FLOUR`). A real word that happens to be close to a recipe word (`flower` for `flour`) can be suggested, which is why every suggestion needs a tap.

### If words are still being cut off
- **Photo quality matters most.** Fill the frame with the page, hold the phone parallel to it, tap the screen to focus, use even light without shadows, and avoid glossy glare. Curved book pages and text near the edge of the frame are read worst.
- **Take the photo in sections** (one column or half a page at a time) and add each one in turn.
- **Printed text only.** ML Kit, Windows OCR and Tesseract do not read handwriting reliably.
- Free alternatives that were considered are in the next section.

### Other free engines
| Option | Notes |
|---|---|
| ML Kit Document Scanner (`Xamarin.GooglePlayServices.MLKit.DocumentScanner` 116.0.0.5) | Free, on-device through Google Play services. Its camera screen crops, straightens and cleans up the page before reading, which is the most likely improvement for cut-off words. It needs Android activity-result code and was not added, because it cannot be tested without a device |
| Tesseract.js inside the MAUI app | The web app's engine could also run in the WebView. It needs about 15 MB of engine and language files bundled for offline use, and is usually less accurate than ML Kit on phone photos |
| Cloud engines (Google Vision, Azure) | Free tiers exist but need an account, a key and internet. Not used, to keep the app free of keys |

---
## RecipeTextParser
**File:** `Application/Services/RecipeTextParser.cs`

Turns plain text into a `RecipeDto`. The import page uses it for pasted text and photo text. Methods:

| Method | Description |
|---|---|
| `Parse(string? name, string text)` | Returns a recipe. A blank `name` uses the guessed title. The title line is not repeated in the description |
| `GuessTitle(string text)` | A line marked `# `, else the first bold line, else the first short line before any heading. Null when the text starts with a heading, a quantity or an ingredient marker. Titles in capitals become title case |

### Fonts and formatting hints
Different fonts reach the parser as two hints at the start of a line:

| Hint | Meaning | Where it comes from |
|---|---|---|
| `# Text` | Title: large text | A pasted web page or document (the first large line), the photo reader (a line much taller than the rest), or typed by you |
| `## Text` or `**Text**` | Heading: a later large line, or a short bold line | A pasted bold line, or typed by you |

`#flour` (a `#` straight in front of a word, no space) is the ingredient marker, not a hint, and is never read as a title.

How headings are used:
- A `#` line wins as the title. Without one, the first bold line before any section is the title.
- A bold line inside the ingredients (`For the sauce:`, `## For the base`) is a group label and is skipped.
- A bold line inside the steps names a stage ("Make the batter"). It is put in front of the next step: `Make the batter: Mix the #flour...`.

**Pasting with fonts.** `SharedComponents/wwwroot/pasteFormat.js` (loaded by both hosts) watches the Recipe Text box. When you paste from a web page, Word or another formatted source, it reads the pasted HTML in a hidden element, finds the most common font size, and writes `# ` before the first clearly larger line (at least 1.3 times the body size), `## ` before later large lines and short bold lines, and `1. ` for numbered lists. Plain pastes with no useful formatting go through unchanged. Scripts, styles and images are dropped.

**Photos.** The three OCR engines report the height of each line. `OcrLayout.ToText` compares each line with the typical height and writes `# ` before the first line that is at least 1.4 times taller, and `## ` before later ones (short lines of 10 words or fewer, not starting with a digit). It needs at least 4 lines to find a typical height.

### Recipe layouts
The parser now recognises the layout of each section (title and byline, ingredient list styles, step styles, and recipes whose ingredients are written only inside the steps) and reads the text with it. See [Recipe Formats](./recipe-formats.md).

### Finding ingredients
- **Headings** (case and punctuation ignored): ingredients (`Ingredients`, `You will need`, `What you need`), steps (`Directions`, `Instructions`, `Method`, `Preparation`, `Steps`, `Procedure`, `How to make`), other (`Notes`, `Tips`, `Nutrition`, `Variations`, `Storage`, `Equipment`).
- **Ingredient lines** start with a digit or fraction (`2 cups flour`, `1/2 tsp`, `400g`), a number word (`one onion`, `half a lemon`), or a portion (`a pinch of salt`, `handful of parsley`). A line is also an ingredient when it says `to taste`, `as needed`, `optional` or `for serving/garnish/frying/greasing` and does not end like a sentence. A numbered step such as `1. Mix` is never an ingredient.
- **Without headings**, lines before the first ingredient line become the description, the ingredient lines are the ingredients, and the lines after them are the steps. A quantity-style line after the steps have started stays an ingredient only when it is short (8 words or fewer).
- **Reading an ingredient line:** number words and portions become quantities (`one` is 1, `half a` is 0.5, `a pinch` is 1 pinch), ranges use the lower number (`1-2 tbsp` is 1 tbsp), brackets and text after a comma become the modifier (`1 (14 oz) can tomatoes` gives modifier `14 oz`, `flour, sifted` gives `sifted`), and `to taste` or `for garnish` at the end become the modifier. A leading `of` is removed. Units must be whole words, so `2 garlic cloves` is no longer read as `2 g` plus `arlic cloves`.
- **Wrapped lines:** a lowercase line after a quantity line is joined to it (`2 cups all-purpose` + `flour`) unless it looks like an ingredient itself (`salt to taste`).

### Steps
A leading `1.`, `1)` or `Step 1` starts a new step and is removed. When steps are numbered, any other line continues the previous step. When they are not, a line continues the previous step unless that step ended with a full stop and the line starts with a capital letter.

`RecipeImportService.ParseIngredientLine` was extended for this: whole-word units (so `g` no longer matches the start of `garlic`), an optional dot after the unit (`tbsp.`), and more units (handful, knob, splash, bunch, stick, packet, package, jar, bottle, drop).

---

## Marking ingredients in steps with #
**File:** `Application/Services/StepIngredientMarker.cs`

Steps use a `#` in front of an ingredient word (`Mix the #flour`) so the wizard can list the ingredients of each step. The parser now adds these markers itself, using the recipe's ingredient list, for pasted text, photo text, and URL imports (`RecipeImport.razor` marks the steps before opening the editor).

`StepIngredientMarker.Mark(text, ingredientNames)` returns the marked text and the marked words:

- **What matches:** the full name, the name without describing words (fresh, chopped, ground, unsalted, all-purpose and so on), and the main word alone. `All-purpose flour` is found as `all-purpose flour`, `flour` or `plain flour`. Singular and plural spellings match (`egg` and `eggs`, `tomato` and `tomatoes`, `leaf` and `leaves`).
- **Where the marker goes:** the marker covers one word, so it goes on the main noun: `freshly ground black #pepper`, `extra virgin olive #oil`. For portions it goes on the thing counted: `#garlic cloves`.
- **Whole words only:** `oil` is not found in `boil` and `salt` is not found in `unsalted`.
- **Too general:** words like `sauce`, `mix`, `filling` and `dressing` are marked only as part of the full name (`soy #sauce`), not on their own.
- **Safe to repeat:** words that already carry a `#` are left alone, so marking twice changes nothing. Every mention in a step is marked.
- **Ambiguity:** two ingredients with the same main word (olive oil and vegetable oil) both match `oil`. The marker cannot say which one, so the ingredient editor treats it as one ingredient (see below).

`StepMarkup` (`Shared/Classes/StepMarkup.cs`) is the one place that reads the `#ingredient` and `@15min` markers from step text. `StepWizardData.RefreshParsed()` uses it to rebuild a step's ingredient and time badges after the text changes.

### Ingredient editor matching
`IngredientSectionEditor` lists one row per word marked with `#`. A marked word now finds the recipe's existing ingredient by exact name, then by its last word, then by any word (`flour` finds `All-purpose flour`, and `eggs` finds `Egg`), so the quantity and unit already read from the text are kept and the ingredient is not listed twice. Ingredients that no step mentions stay as custom rows.

---

## Editing and deleting steps
**File:** `SharedComponents/Components/RecipeCreationWizard/SectionEditor/StepsSectionEditor.razor`

The Steps section of the second wizard step (used by Create, Edit and Import) now has:

- **Delete** on every step. An empty step is deleted at once. A step with text asks "Delete this step? Yes / No" first. The remaining steps are renumbered and their ingredient and time badges are rebuilt.
- **Mark ingredients**, which runs `StepIngredientMarker` over all steps using the recipe's ingredient names. It reports how many more mentions it found.
- Ingredient and time badges that update when you leave the text box, so typing `#flour` or `@15 min` takes effect without leaving the page.

The first wizard step (`RecipeWizardStep1`) already had a "Delete Step" button.

---
## Limits

- **Printed text only.** ML Kit, Windows OCR and Tesseract read printed text well and handwriting poorly.
- **Layout.** Multi-column pages, text over pictures and curved pages are read less well. Photograph straight on, in good light.
- **Mistakes.** OCR confuses `1` and `l`, `0` and `O`, and fractions. Sure cases are fixed automatically, the rest are suggested, and the text is always shown for editing before it is added.
- **Web needs internet** for the first photo (CDN download). The phone apps do not.
- **Language.** English on the web (`eng`). ML Kit uses the Latin script model. Windows uses your profile languages.
- **Not tested on a device.** The parser has unit tests. The camera, ML Kit and Tesseract.js paths build but were not run on a phone or in a browser when this was written. Try a real recipe photo on each before relying on it.

---

## Tests

`v2/RecipeRecorder.Application.Tests`:
- `RecipeFormatTests.cs`: one test per recipe layout (see [Recipe Formats](./recipe-formats.md)).
- `RecipeTextParserTests.cs`: a full cookbook-style page, a supplied name, title guessing, text without headings, unnumbered steps, ingredient lines without a quantity, empty text.
- `ParserThoroughnessTests.cs`: number words, portions, ranges, brackets, commas and "to taste"; attached units and garlic cloves; group labels; marking in steps; descriptions before ingredients; numbered steps that start with a digit; title and heading hints and stage headings; `StepIngredientMarker` (main word, descriptors, singular and plural, portions, whole words, general words, repeat safety); and `OcrLayout` (large lines become title and headings, no hints without size differences or with few lines).
- `WordCheckerTests.cs`: cut-short and misread words, known plurals and endings, unknown names left alone, the user's ingredient names, case, ambiguity, whole-word replacement, and `OcrCleanup` (hyphenated line breaks, ligatures, quotes, `l` for `1`, `O` for `0`, no changes to normal words).

The browser paste script was run in a simulated browser (jsdom) with a formatted paste, a plain paste, and a paste containing script and style tags. That test is not part of the repository. The real browser, camera, ML Kit and Tesseract.js paths were not run on a device.

---
## Android 16 KB page size

Android 15 and later devices can use 16 KB memory pages, and Google Play requires apps that target Android 15 or higher to support them. Every 64-bit native library (`arm64-v8a`, `x86_64`) must have ELF segments aligned to 16384 bytes, and a library stored uncompressed in the APK must start at a 16384-byte offset. 32-bit ABIs are not affected.

**What was wrong.** The first version of this feature used `Xamarin.Google.MLKit.TextRecognition` **116.0.0**. Its native library `libmlkit_google_ocr_pipeline.so` was aligned to **4096** bytes, which is what triggered the Android warning.

**Fix.** The package is now **116.0.1.9** (it brings ML Kit `text-recognition-bundled-common` 117.0.0.9). That version's `libmlkit_google_ocr_pipeline.so` is aligned to **16384** for both `arm64-v8a` and `x86_64`. 116.0.1.10 and later only target .NET 10, so 116.0.1.9 is the newest version that works with this project's .NET 9 Android target.

The newer ML Kit pulls in newer AndroidX libraries, which broke the build with duplicate `androidx.fragment.app.FragmentKt` classes (Fragment 1.9.0 next to Fragment.Ktx 1.8.6.1). `RecipeRecorder.Maui.csproj` therefore pins the matching Kotlin extension packages for Android: `Xamarin.AndroidX.Fragment.Ktx` 1.9.0, `Xamarin.AndroidX.Lifecycle.LiveData` and `.LiveData.Core.Ktx` 2.11.0.1, and `Xamarin.AndroidX.Collection.Ktx` 1.6.0.1. The build has no warnings after this.

**Verified on a Release APK** (`dotnet publish RecipeRecorder.Maui -f net9.0-android -c Release -p:AndroidPackageFormat=apk`): all 410 64-bit libraries (205 for `arm64-v8a`, 205 for `x86_64`) are aligned to 16384, and none is lower. The Release APK stores the libraries compressed, so Android extracts them at install and the zip-offset rule does not apply; the script reports `compressed` for those. Besides the libraries below, the APK contains ahead-of-time compiled assemblies (`libaot-*.dll.so`) and `libassemblies.*.blob.so`, which are also 16384.

**The non-AOT native libraries the app ships:**

| Library | Source | Alignment |
|---|---|---|
| `libmlkit_google_ocr_pipeline.so` | ML Kit text recognition (bundled model) | 16384 (was 4096 in 116.0.0) |
| `libe_sqlite3.so` | `SQLitePCLRaw.lib.e_sqlite3.android` 2.1.10, used by the phone database | 16384 |
| `libmonodroid.so`, `libmonosgen-2.0.so`, `libmono-component-*.so`, `libSystem.*.so`, `libxamarin-app.so`, `libarc.bin.so` | .NET for Android runtime (.NET 9 SDK) | 16384 |

**How to check it again.** Run `scripts/check-android-16kb.ps1 <path to .apk>`. It reads the APK itself and, for each 64-bit library, prints the ELF alignment and (for libraries stored uncompressed) whether the file offset is a multiple of 16384. It exits with an error if anything fails. Run it on a Release APK before uploading to Google Play, and again after any package update, because a NuGet update can bring in a library that was built with 4 KB alignment.

The web and Windows builds have no Android native libraries and are not affected.

---
## iOS (not done)

The iOS and Mac Catalyst targets build but have no recognizer, so photo import is hidden there. When you test on an iPhone, a recognizer using Apple's Vision framework (`VNRecognizeTextRequest`) can be added as `Platforms/iOS/IosPhotoTextRecognizer.cs` and registered under `#elif IOS`. The Info.plist also needs `NSCameraUsageDescription` and `NSPhotoLibraryUsageDescription`.
