using System.Collections.Generic;
using System.Text.Json;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Player
{
    public sealed record SmithingRecipe(HashSet<int> Template, HashSet<int> Base, HashSet<int> Addition, int ResultId);

    public sealed partial class RecipeBook
    {
        private readonly List<SmithingRecipe> _smithing = new();
        public int SmithingCount => _smithing.Count;

        private bool AddSmithing(JsonElement root)
        {
            var template = Ingredient(root.GetProperty("template"));
            var basis = Ingredient(root.GetProperty("base"));
            var addition = Ingredient(root.GetProperty("addition"));
            if (template.Count == 0 || basis.Count == 0 || addition.Count == 0 ||
                !TryResult(root.GetProperty("result"), out int output, out _)) return false;
            _smithing.Add(new SmithingRecipe(template, basis, addition, output));
            return true;
        }

        public SmithingRecipe Smithing(ItemStack[] slots)
        {
            if (slots[0].IsEmpty || slots[1].IsEmpty || slots[2].IsEmpty) return null;
            return _smithing.Find(recipe => recipe.Template.Contains(slots[0].Id) &&
                recipe.Base.Contains(slots[1].Id) && recipe.Addition.Contains(slots[2].Id));
        }
    }
}
