using UnityEngine;

namespace Dojo.Game.Placement
{
    /// <summary>
    /// Marks an art prefab as a portal: a way to the other floors that stands wherever the player
    /// puts it, with no need for anything above or below it.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="ElevatorPiece"/>, a portal is one piece on one floor. Every portal is joined
    /// to every portal on the other floors, and the manager steps through with a fade. The side it
    /// is entered from is the model's -X face, as for the elevator, whose model the placeholder
    /// shares until the real portal asset arrives (ClickUp 14ze67xk1jj).
    /// <para>
    /// It carries no settings on purpose, like <c>FloorPiece</c> and <see cref="ElevatorPiece"/>.
    /// This script exists in two projects - the game and DojoAddressableCreator - and the copies must
    /// stay identical, in an assembly named <c>Dojo.Game</c>: a bundle finds a component by assembly,
    /// namespace and class name.
    /// </para>
    /// </remarks>
    public sealed class PortalPiece : MonoBehaviour
    {
    }
}
