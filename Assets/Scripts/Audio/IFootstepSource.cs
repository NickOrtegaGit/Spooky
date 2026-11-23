/// <summary>
/// What Footsteps needs to know about whoever is walking: whether they are
/// moving, whether they are running, and whether they are you. Implemented
/// by the animators, so the steps always match the animation on screen.
/// </summary>
public interface IFootstepSource
{
    bool IsMoving { get; }

    /// <summary>Sprinting for a player, chasing for the monster.</summary>
    bool IsSprinting { get; }

    /// <summary>The local player's own steps — played quieter.</summary>
    bool IsOwnSteps { get; }
}
