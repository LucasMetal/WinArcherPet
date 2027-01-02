using System.Windows;

namespace WinArcherPet.Characters;

public enum CharacterActivity
{
    Idle,
    BoredLookLeft,
    BoredLookRight,
    BoredFootTap,
    BoredYawn,
    BoredWalk,
    Aiming,
    Drawing,
    Recoil,
    Reloading
}

public readonly record struct CharacterRenderState(
    double WorldAimAngleRad,
    bool FacingLeft,
    double DrawProgress,
    double RecoilProgress,
    CharacterActivity Activity,
    double ActivityTime,
    double TotalTime,
    bool IsBlinking,
    double ReloadProgress = 0.0,
    double WalkPhase = 0.0,
    double WalkAmount = 0.0);

public interface IProjectileVisual
{
    FrameworkElement RootVisual { get; }
    void SetEmbedded(bool embedded);
}

public interface ICharacterVisual
{
    string Id { get; }
    string DisplayName { get; }
    double LogicalWidth { get; }
    double LogicalHeight { get; }
    FrameworkElement RootVisual { get; }

    /// <summary>
    /// Returns the projectile spawn position in logical canvas coordinates (0..LogicalWidth, 0..LogicalHeight).
    /// </summary>
    Point GetProjectileSpawnLocal();

    void Update(CharacterRenderState state);

    /// <summary>
    /// Creates a projectile visual whose tip is positioned at (0, 0) pointing along +X.
    /// </summary>
    IProjectileVisual CreateProjectileVisual();
}
