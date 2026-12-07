using UnityEngine;

// One shared, depth-tested material for world-space TextMesh labels (door readers, guard/card badges).
// The built-in font material (GUI/Text) ignores depth, so labels showed through doors and walls.
// The LegacyRuntime font is dynamic: its atlas texture can be rebuilt, so the material follows it.
public static class ColonyLabelText
{
    public const string ShaderName = "After Seconds/Depth Text";
    static Material shared;

    public static Font Font => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    public static Material Material
    {
        get
        {
            var font = Font;
            if (shared) { shared.mainTexture = font.material.mainTexture; return shared; }
            var shader = Shader.Find(ShaderName);
            if (!shader)
            {
                Debug.LogWarning("ColonyLabelText: shader '" + ShaderName + "' missing; labels keep the font material.");
                return font.material;
            }
            shared = new Material(shader) { name = "ColonyLabelText", mainTexture = font.material.mainTexture, hideFlags = HideFlags.DontSave };
            Font.textureRebuilt -= Follow;
            Font.textureRebuilt += Follow;
            return shared;
        }
    }

    static void Follow(Font font)
    {
        if (shared && font == Font) shared.mainTexture = font.material.mainTexture;
    }
}
