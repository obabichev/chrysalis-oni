using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game;

public enum MaterialMode
{
    Normal,
    VertexLightOnly,
    HighlightMissing,
}

/// <summary>F3 debug views: textures + light, baked light only, or everything grey except missing textures.</summary>
public static class MaterialModes
{
    public static MaterialMode Next(MaterialMode mode) => (MaterialMode)(((int)mode + 1) % 3);

    public static void Apply(IEnumerable<MaterialSlot> slots, MaterialMode mode)
    {
        var light = new Color(LevelBuilder.VertexLightScale, LevelBuilder.VertexLightScale, LevelBuilder.VertexLightScale);
        foreach (var slot in slots)
        {
            var material = slot.Material;
            switch (mode)
            {
                case MaterialMode.Normal:
                    material.AlbedoTexture = slot.Texture;
                    material.VertexColorUseAsAlbedo = true;
                    material.AlbedoColor = light;
                    break;
                case MaterialMode.VertexLightOnly:
                    material.AlbedoTexture = null;
                    material.VertexColorUseAsAlbedo = true;
                    material.AlbedoColor = light;
                    break;
                case MaterialMode.HighlightMissing:
                    material.AlbedoTexture = slot.Missing ? slot.Texture : null;
                    material.VertexColorUseAsAlbedo = !slot.Missing;
                    material.AlbedoColor = slot.Missing ? Colors.White : new Color(0.25f, 0.25f, 0.25f);
                    break;
            }
        }
    }
}
