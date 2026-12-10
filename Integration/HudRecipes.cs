using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.World;
using Recipe = TerrariaVoxel_Dev.Engine.Player.Recipe;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class Hud
    {
        private readonly Dictionary<Recipe, bool> _recipeCraftable = new Dictionary<Recipe, bool>();
        private string _recipeSearch = "";
        private bool _recipeTyping, _craftableOnly;
        private int _recipeState;
        private Recipe _ghostRecipe;

        private Rectangle RecipeButton(VoxelGame g) => g.Screen == Screen.CraftingTable
            ? new Rectangle(_panel.X + 5 * Gui, _panel.Y + 33 * Gui, 20 * Gui, 18 * Gui)
            : new Rectangle(_panel.X + 104 * Gui, _panel.Y + 61 * Gui, 20 * Gui, 18 * Gui);

        private Rectangle RecipeRect(int x, int y, int w, int h)
            => new Rectangle(_w / 2 + (-73 - 86 + x) * Gui, _h / 2 + (-83 + y) * Gui, w * Gui, h * Gui);
        private Rectangle RecipeCell(int i) => RecipeRect(11 + 25 * (i % 5), 31 + 25 * (i / 5), 25, 25);
        private Rectangle RecipeTab(int i) => RecipeRect(-30, 3 + i * 27, 35, 27);

        private void RefreshRecipes(VoxelGame g, bool resetPage = true)
        {
            _bookRecipes.Clear();
            if (g.Recipes == null) return;
            foreach (var r in g.Recipes.Recipes)
            {
                var item = Items.Get(r.ResultId);
                if (item == null || !Java26Registries.IsGameplayItem(item.Name) || !r.Fits(g.GridSize) ||
                    (_recipeFilter >= 0 && (int)r.Category != _recipeFilter)) continue;
                if (_recipeSearch.Length != 0 && !item.DisplayName.Contains(_recipeSearch, StringComparison.OrdinalIgnoreCase)
                    && !item.Name.Contains(_recipeSearch, StringComparison.OrdinalIgnoreCase)) continue;
                if (!_craftableOnly || Craftable(g, r)) _bookRecipes.Add(r);
            }
            _bookRecipes.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
            _recipePage = resetPage ? 0 : Math.Min(_recipePage, Math.Max(0, (_bookRecipes.Count - 1) / RecipesPerPage));
        }

        private bool Craftable(VoxelGame g, Recipe r)
        {
            if (!_recipeCraftable.TryGetValue(r, out bool ok)) _recipeCraftable[r] = ok = g.FillCraftGrid(r, preview: true);
            return ok;
        }

        private void RefreshCraftable(VoxelGame g)
        {
            var hash = new HashCode();
            hash.Add(g.GridSize);
            Add(g.Inv.Cursor);
            foreach (var s in g.Inv.Slots) Add(s);
            foreach (var s in g.Inv.Craft) Add(s);
            int updated = hash.ToHashCode();
            if (_recipeState == updated) return;
            _recipeState = updated;
            _recipeCraftable.Clear();
            if (_craftableOnly) RefreshRecipes(g, false);
            void Add(ItemStack s) { hash.Add(s.Id); hash.Add(s.Count); hash.Add(s.Damage); }
        }

        private void UpdateRecipeSearch(VoxelGame g)
        {
            if (!_recipeTyping) return;
            PlayerInput.WritingText = true;
            string value = Main.GetInputText(_recipeSearch);
            if (value.Length > 50) value = value.Substring(0, 50);
            if (value != _recipeSearch) { _recipeSearch = value; RefreshRecipes(g); }
            if (Main.inputTextEnter || Main.inputTextEscape) EndRecipeSearch();
        }

        private void EndRecipeSearch()
        {
            if (!_recipeTyping) return;
            _recipeTyping = false;
            try { SDL2.SDL.SDL_StopTextInput(); } catch { }
        }

        private bool HandleRecipeBook(VoxelGame g, Vector2 p)
        {
            if (g.Recipes == null) return false;
            if (In(RecipeButton(g), p))
            {
                UiClick();
                _recipeBookOpen = !_recipeBookOpen;
                Layout(_w, _h);
                _ghostRecipe = null;
                EndRecipeSearch();
                if (_recipeBookOpen) { RefreshCraftable(g); RefreshRecipes(g); }
                return true;
            }
            if (!_recipeBookOpen) return false;
            if (In(RecipeRect(8, 10, 100, 19), p))
            {
                _recipeTyping = true;
                try { SDL2.SDL.SDL_StartTextInput(); } catch { }
                return true;
            }
            EndRecipeSearch();
            for (int t = 0; t < 5; t++)
            {
                if (!In(RecipeTab(t), p) || In(RecipeRect(5, 0, 142, 166), p)) continue;
                _recipeFilter = (int)RecipeTabs[t].category;
                RefreshRecipes(g);
                return true;
            }
            if (!In(RecipeRect(0, 0, 147, 166), p)) return false;
            if (In(RecipeRect(110, 12, 26, 16), p))
            {
                _craftableOnly = !_craftableOnly;
                RefreshCraftable(g);
                RefreshRecipes(g);
                return true;
            }
            if (In(RecipeRect(38, 137, 12, 17), p)) { _recipePage = Math.Max(0, _recipePage - 1); return true; }
            if (In(RecipeRect(93, 137, 12, 17), p))
            {
                _recipePage = Math.Min(Math.Max(0, (_bookRecipes.Count - 1) / RecipesPerPage), _recipePage + 1);
                return true;
            }
            for (int i = 0; i < RecipesPerPage; i++)
            {
                int index = _recipePage * RecipesPerPage + i;
                if (index >= _bookRecipes.Count || !In(RecipeCell(i), p)) continue;
                UiClick();
                var r = _bookRecipes[index];
                _selectedSlot = _lastTapped = -1;
                _splitCount = 0;
                _ghostRecipe = g.FillCraftGrid(r) ? null : r;
                break;
            }
            return true;
        }

        private static readonly (RecipeCategory category, string icon, string second)[] RecipeTabs =
        {
            ((RecipeCategory)(-1), "compass", null), (RecipeCategory.Equipment, "iron_axe", "golden_sword"),
            (RecipeCategory.Building, "bricks", null), (RecipeCategory.Misc, "lava_bucket", "apple"),
            (RecipeCategory.Redstone, "redstone", null)
        };

        private void DrawRecipeBook(SpriteBatch sb, VoxelGame g, Texture2D px)
        {
            void Sprite(string name, Rectangle r, Color fallback)
            {
                Texture2D t = _pack.JavaIfExists("gui/sprites/recipe_book/" + name);
                if (t != null) sb.Draw(t, r, Color.White);
                else sb.Draw(px, r, fallback);
            }
            Rectangle toggle = RecipeButton(g);
            Sprite(Pressed(toggle) ? "button_highlighted" : "button", toggle, new Color(68, 98, 68));
            if (!_recipeBookOpen) return;
            RefreshCraftable(g);
            Rectangle panel = RecipeRect(0, 0, 147, 166);
            if (_pack.JavaIfExists("gui/recipe_book") is Texture2D book)
                sb.Draw(book, panel, new Rectangle(1, 1, 147, 166), Color.White);
            else sb.Draw(px, panel, new Color(198, 198, 198));

            if (_pack.JavaIfExists("gui/sprites/icon/search") is Texture2D magnifier)
                sb.Draw(magnifier, RecipeRect(9, 13, 13, 13), Color.White);
            string prompt = _recipeSearch.Length == 0 && !_recipeTyping ? "Search..." : _recipeSearch;
            if (Font.Loaded)
                while (prompt.Length > 0 && Font.Width(prompt) > 81) prompt = prompt.Substring(_recipeTyping ? 1 : 0, prompt.Length - 1);
            Text(sb, prompt, RecipeRect(25, 16, 0, 0).Location.ToVector2(),
                _recipeSearch.Length == 0 && !_recipeTyping ? Color.Gray : Color.White, Gui);
            Sprite(_craftableOnly ? "filter_enabled" : "filter_disabled", RecipeRect(110, 12, 26, 16), new Color(76, 76, 76));
            for (int i = 0; i < RecipeTabs.Length; i++)
            {
                var (category, icon, second) = RecipeTabs[i];
                Rectangle r = RecipeTab(i);
                bool selected = _recipeFilter == (int)category;
                if (selected) r.X -= 2 * Gui;
                Sprite(selected ? "tab_selected" : "tab", r, new Color(154, 154, 154));
                DrawStack(sb, new ItemStack(Items.IdOf(icon), 1),
                    new Rectangle(r.X + (second == null ? 9 : 3) * Gui, r.Y + 5 * Gui, 16 * Gui, 16 * Gui));
                if (second != null) DrawStack(sb, new ItemStack(Items.IdOf(second), 1),
                    new Rectangle(r.X + 14 * Gui, r.Y + 5 * Gui, 16 * Gui, 16 * Gui));
            }

            for (int i = 0; i < RecipesPerPage; i++)
            {
                int index = _recipePage * RecipesPerPage + i;
                if (index >= _bookRecipes.Count) break;
                var r = _bookRecipes[index];
                var cell = RecipeCell(i);
                bool ok = Craftable(g, r);
                Sprite(ok ? "slot_craftable" : "slot_uncraftable", cell, ok ? Color.Gray : new Color(110, 70, 70));
                DrawStack(sb, new ItemStack(r.ResultId, 1), new Rectangle(cell.X + 4 * Gui, cell.Y + 4 * Gui, 16 * Gui, 16 * Gui));
            }
            int pages = Math.Max(1, (_bookRecipes.Count + RecipesPerPage - 1) / RecipesPerPage);
            if (pages > 1)
            {
                if (_recipePage > 0) Sprite("page_backward", RecipeRect(38, 137, 12, 17), Color.Gray);
                if (_recipePage + 1 < pages) Sprite("page_forward", RecipeRect(93, 137, 12, 17), Color.Gray);
                Text(sb, $"{_recipePage + 1}/{pages}", RecipeRect(73, 143, 0, 0).Location.ToVector2(), Color.White, Gui, 0.5f);
            }
        }

        private void DrawGhostIngredient(SpriteBatch sb, Rectangle r, int i, int n, Texture2D px)
        {
            if (_ghostRecipe == null || !_recipeBookOpen) return;
            int x = i % 3, y = i / 3;
            HashSet<int> items = null;
            if (_ghostRecipe.Shapeless != null)
            {
                int index = y * n + x;
                if (index < _ghostRecipe.Shapeless.Count) items = _ghostRecipe.Shapeless[index];
            }
            else if (x < _ghostRecipe.Width && y < _ghostRecipe.Height)
                items = _ghostRecipe.Pattern[y * _ghostRecipe.Width + x];
            if (items == null) return;
            foreach (int id in items)
            {
                DrawStack(sb, new ItemStack(id, 1), r);
                sb.Draw(px, r, Color.Black * 0.40f);
                break;
            }
        }
    }
}
