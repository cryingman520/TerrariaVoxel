using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class Hud
    {
        private const int CreativePageSize=54;
        private int _creativePage;
        private static readonly Lazy<ItemDef[]> CreativeItems=new(() => Items.All
            .Where(item=>Java26Registries.IsGameplayItem(item.Name))
            .OrderBy(item=>item.DisplayName,StringComparer.Ordinal).ToArray());

        private int CreativePages => Math.Max(1,(CreativeItems.Value.Length+CreativePageSize-1)/CreativePageSize);
        private Rectangle CreativeButton(int left,int width)
            => new(_panel.X+left*Gui,_panel.Y+140*Gui,width*Gui,16*Gui);
        private Rectangle CreativeSlot(int index) => SlotRect(8+(index%9)*18,20+(index/9)*18);

        private void CreativePress(VoxelGame game,Vector2 pos)
        {
            if(!In(_panel,pos)) { game.CloseScreen();return; }
            if(In(CreativeButton(8,22),pos)) { _creativePage=Math.Max(0,_creativePage-1);return; }
            if(In(CreativeButton(145,22),pos)) { _creativePage=Math.Min(CreativePages-1,_creativePage+1);return; }
            if(In(CreativeButton(63,49),pos)) { game.Screen=Screen.Inventory;return; }
            var list=CreativeItems.Value;
            for(int i=0;i<CreativePageSize;i++)
            {
                int at=_creativePage*CreativePageSize+i;
                if(at>=list.Length || !In(CreativeSlot(i),pos)) continue;
                ItemDef item=list[at];
                int given=item.MaxStack-game.Inv.Add(item.Id,item.MaxStack);
                game.Toast=given>0?item.DisplayName:"Inventory full";
                game.ToastTicks=40;
                return;
            }
        }

        private void DrawCreativeCatalog(SpriteBatch sb,VoxelGame game,Texture2D pixel)
        {
            sb.Draw(pixel,_panel,new Color(42,57,64));
            Text(sb,"Creative inventory",new Vector2(_panel.X+8*Gui,_panel.Y+6*Gui),Color.White,Gui);
            Text(sb,$"{_creativePage+1}/{CreativePages}",new Vector2(_panel.Right-9*Gui,_panel.Y+6*Gui),Color.LightGray,Gui,1);
            var list=CreativeItems.Value;
            for(int i=0;i<CreativePageSize;i++)
            {
                var rect=CreativeSlot(i);
                sb.Draw(pixel,rect,new Color(76,91,93));
                int index=_creativePage*CreativePageSize+i;
                if(index<list.Length) DrawStack(sb,new ItemStack(list[index].Id,1),rect);
            }
            foreach(var (left,width,caption) in new[]{(8,22,"<"),(63,49,"Inventory"),(145,22,">")})
            {
                var rect=CreativeButton(left,width);
                sb.Draw(pixel,rect,new Color(62,101,96));
                Text(sb,caption,new Vector2(rect.Center.X,rect.Center.Y),Color.White,Gui,.5f,.5f);
            }
        }
    }
}
