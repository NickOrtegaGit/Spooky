using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-only catch detection: contact hands the player to CaptureTree,
/// which decides where they go.
///
/// Only while chasing: bumping into the monster in the dark is a scare, not
/// a catch — there is time to get away before it notices. Contact is checked
/// every physics step, not just on first touch, so a player still touching
/// it when the chase starts is caught then.
/// </summary>
public class MonsterCatch : NetworkBehaviour
{
    private MonsterAI ai;

    private void Awake() => ai = GetComponentInParent<MonsterAI>();

    private void OnCollisionEnter2D(Collision2D collision) => TryCatch(collision.collider);
    private void OnCollisionStay2D(Collision2D collision) => TryCatch(collision.collider);
    private void OnTriggerEnter2D(Collider2D other) => TryCatch(other);
    private void OnTriggerStay2D(Collider2D other) => TryCatch(other);

    private void TryCatch(Collider2D other)
    {
        if (!IsServer) return;
        if (ai != null && ai.CurrentState != MonsterAI.State.Chase) return;

        var state = other.GetComponent<PlayerState>();
        // Hiding, including getting in and out, is safe; so are the seconds
        // after a rescue (ServerCanBeCaptured).
        if (state == null || state.IsHiding) return;

        bool caught = ai != null
            ? ai.ServerTryCapture(state)
            : CaptureTree.Capture(state, new Bounds(transform.position, Vector3.one * 0.5f));
        if (caught) Debug.Log($"Monster caught player {other.name}.");
    }
}
