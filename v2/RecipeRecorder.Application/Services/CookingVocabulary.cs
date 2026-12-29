namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// A built-in list of words found in recipes. <see cref="RecipeWordChecker"/> uses it, together with the user's
    /// own ingredient names, to suggest corrections for words that OCR misread or cut short.
    /// Base forms only (singular, present tense). Plurals and "-ed/-ing" forms are matched separately.
    /// </summary>
    public static class CookingVocabulary
    {
        private const string Words = @"
cup tablespoon teaspoon tbsp tsp ounce pound gram kilogram milliliter liter litre pinch dash handful knob splash
drizzle sprinkle bunch sprig clove slice stick can jar packet package bottle piece stalk head fillet inch centimeter
degree fahrenheit celsius minute hour second overnight half quarter third whole one two three four five six seven eight
nine ten eleven twelve dozen few several each every about approximately
bake boil simmer fry saute sear roast grill broil steam poach blanch braise stew toast brown melt dissolve whisk beat
stir mix blend fold knead roll cut chop dice mince slice grate shred peel core seed trim pit crush mash puree strain
drain rinse wash dry pat season salt taste sprinkle toss coat dip dredge brush glaze baste marinate chill freeze thaw
refrigerate cool rest set rise proof preheat heat reduce cover uncover remove transfer place put pour add combine
stir sift measure divide spread layer arrange serve garnish top finish repeat continue cook prepare grease line
lightly gently thoroughly evenly gradually slowly quickly immediately occasionally constantly frequently
until minutes before after while when then once twice again finely roughly coarsely thinly thickly
bowl pan pot skillet saucepan casserole dish tray sheet rack oven stove burner microwave blender processor mixer
whisk spatula spoon fork knife board colander sieve strainer foil parchment paper towel plate platter lid
flour sugar salt pepper butter oil margarine shortening lard egg milk cream yogurt cheese buttermilk water broth stock
vanilla extract baking powder soda yeast cornstarch cornmeal oats oat rice pasta noodle spaghetti macaroni bread
breadcrumb cracker tortilla dough batter crust pastry pie cake cookie brownie muffin pancake waffle
chicken beef pork lamb turkey duck bacon ham sausage steak mince meatball fish salmon tuna cod shrimp prawn crab lobster
oyster mussel clam anchovy sardine tofu tempeh bean lentil chickpea pea
onion garlic ginger shallot leek scallion chive carrot celery potato tomato cucumber lettuce spinach kale cabbage
broccoli cauliflower pepper mushroom zucchini courgette squash pumpkin eggplant aubergine corn beet radish turnip parsnip
asparagus avocado olive artichoke fennel herb parsley cilantro coriander basil oregano thyme rosemary sage mint dill bay
cumin paprika cinnamon nutmeg clove cardamom turmeric chili chilli cayenne mustard vinegar soy sauce ketchup mayonnaise
honey syrup molasses jam jelly nut almond walnut pecan cashew peanut pistachio hazelnut sesame seed raisin date fig
apple banana orange lemon lime lemon berry strawberry blueberry raspberry blackberry cherry grape peach pear plum mango
pineapple melon coconut cranberry apricot
chocolate cocoa sprinkles marshmallow gelatin wine beer rum brandy whiskey juice zest peel
fresh frozen canned dried ground chopped diced minced sliced grated shredded crushed melted softened beaten cooked raw
ripe large small medium thin thick lean boneless skinless unsalted salted sweet sour hot cold warm cool smooth golden
tender crisp crispy soft firm light dark heavy plain optional extra virgin organic
ingredient direction instruction method step serving serve yield preparation time total prep note tip nutrition
calorie protein carbohydrate fat fiber
mixture texture flavor flavour taste surface bottom side edge center middle top
degrees temperature
";

        private static readonly Lazy<HashSet<string>> Set = new(() =>
            new HashSet<string>(
                Words.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase));

        /// <summary>The built-in words, lower case.</summary>
        public static IReadOnlyCollection<string> All => Set.Value;
    }
}
