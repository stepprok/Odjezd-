using Microsoft.Xna.Framework.Input;
using RailwayShared.Core;
using RailwayShared.Data;

namespace RailwayEditor;

public class EditorGame : RailwayGame
{
    public EditorGame() : base("Railway Editor") { }

    protected override void HandleInput()
    {
        bool ctrl = CurrentKeys.IsKeyDown(Keys.LeftControl) || CurrentKeys.IsKeyDown(Keys.RightControl);
        if (ctrl && WasPressed(Keys.S))
        {
            JsonStore.Save(ProjectPaths.Resolve(Settings.MapFile), Map);
            Window.Title = $"Railway Editor - {Map.Name} (uloženo)";
        }
    }
}