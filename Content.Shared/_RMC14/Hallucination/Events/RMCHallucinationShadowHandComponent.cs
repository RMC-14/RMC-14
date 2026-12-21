using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationShadowHandComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(20);

    [DataField]
    public int HandsMin = 1;

    [DataField]
    public int HandsMax = 3;

    [DataField]
    public TimeSpan StaggerMax = TimeSpan.FromSeconds(1.5);

    [DataField]
    public int Candidates = 24;

    [DataField]
    public float MinDistance = 4;

    [DataField]
    public float MaxDistance = 6.5f;

    [DataField]
    public float MinSpread = 50;

    [DataField]
    public float Darkness = 0.06f;

    [DataField]
    public float Speed = 1.3f;

    [DataField]
    public float LungeSpeed = 12;

    [DataField]
    public float RetractSpeed = 10;

    [DataField]
    public float GrabRange = 0.8f;

    [DataField]
    public float MaxReach = 9;

    [DataField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(14);

    [DataField]
    public TimeSpan Hold = TimeSpan.FromSeconds(0.25);

    [DataField]
    public float PoolRadius = 0.45f;

    [DataField]
    public TimeSpan PoolGrow = TimeSpan.FromSeconds(0.6);

    [DataField]
    public TimeSpan PoolShrink = TimeSpan.FromSeconds(0.5);

    [DataField]
    public TimeSpan EyesLead = TimeSpan.FromSeconds(1.2);

    [DataField]
    public Color EyeColor = Color.FromHex("#E8DC9A");

    [DataField]
    public float EyeAlpha = 0.8f;

    [DataField]
    public int Joints = 10;

    [DataField]
    public float Thickness = 0.16f;

    [DataField]
    public float WristThickness = 0.05f;

    [DataField]
    public float Wobble = 0.12f;

    [DataField]
    public float FingerLength = 0.28f;

    [DataField]
    public float MaxAlpha = 0.95f;

    [DataField]
    public string GrabMessage = "Something cold grabs at you!";

    [DataField]
    public SoundSpecifier GrabSound = new SoundPathSpecifier("/Audio/Weapons/punchmiss.ogg");

    [DataField]
    public float Kick = 0.25f;

    [DataField]
    public float YankDistance = 1.5f;

    [DataField]
    public float YankSpeed = 4;

    [DataField]
    public TimeSpan YankGrace = TimeSpan.FromSeconds(5);

    [DataField]
    public string YankMessage = "Something cold wrenches {0} out of your hand!";

    [DataField]
    public float DimRange = 8;

    [DataField]
    public float DimDistance = 5;

    [DataField]
    public float DimDepth = 0.65f;

    [DataField]
    public float DimRate = 1.5f;
}
