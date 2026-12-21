namespace RecipeRecorder.SharedComponents.Components.TabNavigation
{
    public class TabItem
    {
        public string Label { get; set; } = "";
        public string URL { get; set; } = "#";
        public bool Visible { get; set; } = true;
        /// <summary>Bootstrap Icons class name, e.g. "bi-house-fill".</summary>
        public string Icon { get; set; } = "bi-circle";
    }
}
