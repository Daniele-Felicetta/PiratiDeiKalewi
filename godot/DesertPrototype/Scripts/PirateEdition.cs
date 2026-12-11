using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using PryingEyes;

namespace DesertPrototype
{
    /// <summary>Which edition this is: the export preset "Pirati dei Kalewi" carries the feature "pirati", and --pirati asks
    /// for it from the editor or from any build. This runs before the engine is up, so it only says how to decide.</summary>
    internal static class PirateEdition
    {
#pragma warning disable CA2255 // the game is a library only because Godot loads it: nobody else references it
        [ModuleInitializer]
        internal static void Offer()
        {
            Edition.Chooser = () => OS.HasFeature("pirati") || OS.GetCmdlineArgs().Contains("--pirati") || OS.GetCmdlineUserArgs().Contains("--pirati");
            GodotKit.Wording.Translate = Edition.T;
        }
#pragma warning restore CA2255
    }
}
