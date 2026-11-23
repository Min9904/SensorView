using AnchorChain;
using SensorView;
using UnityEngine;

// Example Sensor View addon (API 4 and 5): "cosmetic search". It changes only how seeker SEARCH cones look - their colour, how
// strong they are, their shape, and whether other sides' cones show - and leaves everything else alone. It does this with a
// display filter (FilterShape) and a cone outline (CrossSection): it does not take the seeker cones over, so Sensor View still
// decides which cones exist, where they are, and what the player may see. Its rows show under its switch in the Mods tab.
// Not installed; build it to check the API, or copy it to start your own look mod.

[ACPlugin("example.sensorview.cosmeticsearch", "Sensor View cosmetic search (example)", "1.0", after: new[] { "local.sensorview" })]
public class CosmeticSearchEntry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        if (!SensorViewApi.Has("filters")) return;   // older Sensor View: no display filters
        SensorViewApi.RegisterModule("example.cosmeticsearch", new CosmeticSearch());
    }
}

public enum SearchConeShape { Round, Diamond, Box }

public sealed class CosmeticSearch : SensorViewModule
{
    public override string Name => "Cosmetic search (example)";
    public override string Description => "Restyles seeker search cones: colour, strength, shape. Changes the look only.";
    public override int MinApi => 5;

    private SensorViewSetting<bool> _recolour, _ownOnly;
    private SensorViewColour _colour;
    private SensorViewSetting<float> _strength;
    private SensorViewSetting<SearchConeShape> _shape;

    // outlines round the cone's axis, in units of its own radius (x across, y up)
    private static readonly Vector2[] Diamond = { new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f), new Vector2(0f, -1f) };
    private static readonly Vector2[] Box = SensorViewApi.Rectangle(0.8f, 0.8f);

    public override void Settings(SensorViewSettings s)
    {
        _recolour = s.Switch("Recolour", "Own colour for search cones", true, "Off: search cones keep Sensor View's colour.");
        _colour = s.Colour("Colour", "Search cone colour", new Color(0.35f, 0.9f, 1f));
        _strength = s.Slider("Strength", "Search cone strength (x)", 1.5f, 0.25f, 4f, 0.25f,
            "Multiplies the opacity Sensor View gives a search cone (1 = unchanged).");
        _shape = s.Choice("Shape", "Search cone shape", SearchConeShape.Round, "Round is Sensor View's own cone; the others have flat ends.");
        _ownOnly = s.Switch("OwnOnly", "Hide other sides' search cones", false,
            "Only hides the drawing: labels, end markers and what other addons are told stay the same.");
    }

    // every beam, cone and link passes through here just before it is drawn; the shape object is reused, so keep nothing
    public override void FilterShape(SensorViewShape shape)
    {
        if (shape.Kind != SensorViewShapeKind.SearchCone) return;
        if (_ownOnly.Value && shape.Weapon != null && !IsOwn(shape))
        {
            shape.Hidden = true;
            return;
        }
        if (_recolour.Value && _colour != null) shape.Color = _colour.Value;
        shape.Opacity = Mathf.Clamp01(shape.Opacity * _strength.Value);
    }

    public override Vector2[] CrossSection(SensorViewShape shape)
    {
        if (shape.Kind != SensorViewShapeKind.SearchCone) return null;
        switch (_shape.Value)
        {
            case SearchConeShape.Diamond: return Diamond;
            case SearchConeShape.Box: return Box;
            default: return null;   // round: Sensor View's own cone
        }
    }

    // the view's own answer to "is this one of mine" (fair-mode safe: it only says what the view already shows)
    private static bool IsOwn(SensorViewShape shape)
    {
        SensorViewInfo info = shape.Info;
        int i = info.IndexOf(shape.Weapon);
        return i >= 0 && info.OwnAt(i);
    }
}
