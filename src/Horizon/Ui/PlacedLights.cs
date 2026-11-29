using System;
using System.Collections.Generic;
using ACE.DatLoader;
using ACE.DatLoader.FileTypes;
using Decal.Adapter;
using UtilityBelt.Service;

namespace Horizon.Ui {
    /// <summary>
    /// The lights the dats give the world's placed objects outdoors (lamp posts, braziers), which the game doesn't light
    /// with: Hebian-to's lamp posts glow, but neither of its light lists had them (seen in the game, November 2026). A
    /// placed object (a landblock's LandblockInfo, cell dat 0xXXYYFFFE: its Objects and Buildings) is a Setup, and a
    /// Setup carries Lights: a place in the model, a colour, an intensity and a falloff, as the game's own lamps have.
    /// So for the 3x3 landblocks round you each is turned and placed as its object, and joins the lamp pass's lights
    /// (with LampLightOptions.FireLight), unless the game already has a light there. Read once a landblock, on the
    /// game's thread (the dat readers aren't safe on another), Setups' lights kept by id. Surfaces painted with fire
    /// (a fireplace's embers) are lights too (PlacedLights.Fires.cs). Untested in the game when written.
    /// </summary>
    internal static partial class PlacedLights {
        private static readonly Dictionary<uint, List<PlacedLight>> byBlock = new Dictionary<uint, List<PlacedLight>>();
        private static readonly Dictionary<uint, SetupModel> setups = new Dictionary<uint, SetupModel>();
        private static bool failed;
        private static int loggedBlocks;

        /// <summary>The placed objects' lights round your landblock (0xXXYY), added to the game's.</summary>
        public static void AddTo(List<GameLight> lights, uint landblock) {
            if (failed || DrawDistance.QuietNow) {
                return;
            }

            try {
                var gameCount = lights.Count;
                var x0 = (int)(landblock >> 8);
                var y0 = (int)(landblock & 0xFF);
                var seconds = (System.Environment.TickCount & 0x3FFFFFFF) / 1000f;

                for (var dx = -1; dx <= 1; dx++) {
                    for (var dy = -1; dy <= 1; dy++) {
                        var x = x0 + dx;
                        var y = y0 + dy;

                        if (x < 0 || y < 0 || x > 0xFE || y > 0xFE) {
                            continue;
                        }

                        LightsOf((uint)((x << 8) | y));
                    }
                }

                // the blocks' indoor cells, a few a frame, into the lists just made
                ReadSomeCells();

                for (var dx = -1; dx <= 1; dx++) {
                    for (var dy = -1; dy <= 1; dy++) {
                        var x = x0 + dx;
                        var y = y0 + dy;

                        if (x < 0 || y < 0 || x > 0xFE || y > 0xFE) {
                            continue;
                        }

                        foreach (var l in LightsOf((uint)((x << 8) | y))) {
                            var (east, north) = RenderOrigin.InFrame(l.Block, l.X, l.Y);
                            var game = GameMatch(lights, gameCount, l);

                            // the game has this light already: at the model's offset, so it's moved into the lamp
                            if (game >= 0) {
                                if (l.FromModel) {
                                    var moved = lights[game];
                                    moved.East = east;
                                    moved.North = north;
                                    moved.Height = l.Z;
                                    lights[game] = moved;
                                }

                                continue;
                            }

                            var flicker = l.Fire ? FireLights.Flicker(l.Seed, seconds) : 1;
                            var (red, green, blue) = LampColour(l.Colour);
                            lights.Add(new GameLight {
                                Type = 0, Cell = (l.Block << 16) | (l.Indoor ? 0x100u : 0), East = east, North = north,
                                Height = l.Z,
                                Red = l.Fire ? FireLights.Red * flicker : red,
                                Green = l.Fire ? FireLights.Green * flicker : green,
                                Blue = l.Fire ? FireLights.Blue * flicker : blue,
                                Intensity = l.Intensity, Falloff = l.Falloff,
                            });
                        }
                    }
                }
            }
            catch (Exception ex) {
                failed = true;
                PluginCore.LogFile("[lamps] placed objects' lights stopped for the session: " + ex.Message);
            }
        }

        /// <summary>
        /// A placed light's colour, 0xRRGGBB as the client reads it (RGBColor::SetColor32, 0x451A60). The game never
        /// lights with these, so nobody has seen them: the lamp posts in landblock 8090 carry 0x0064FF, a deep blue,
        /// and the snow round every post in town went bright blue under flames that burn yellow (the user's
        /// screenshots, November 2026). Given as it is: the lamp pass warms a cool one as it does the game's own lamps
        /// (DepthShading.LampWarm), so both follow the same rule.
        /// </summary>
        private static (float Red, float Green, float Blue) LampColour(uint colour) {
            return (((colour >> 16) & 0xFF) / 255f, ((colour >> 8) & 0xFF) / 255f, (colour & 0xFF) / 255f);
        }

        /// <summary>
        /// Which of the game's own lights (the first gameCount) is this placed light, -1 for none: one within a meter
        /// of where the game puts it (for a model's light, the model's offset; for a fire, its place). The first build
        /// also took any light of the same colour, intensity and falloff within 10 m for it, which dropped two real
        /// lanterns outside 8090's portal hut: both they and the game's lanterns inside sat 2.8 m off their lamps.
        /// </summary>
        private static int GameMatch(List<GameLight> lights, int gameCount, PlacedLight placed) {
            var (east, north) = placed.FromModel
                ? RenderOrigin.InFrame(placed.Block, placed.GameX, placed.GameY)
                : RenderOrigin.InFrame(placed.Block, placed.X, placed.Y);
            var height = placed.FromModel ? placed.GameZ : placed.Z;

            for (var i = 0; i < gameCount; i++) {
                var g = lights[i];

                // only the game's steady lights are a placed object's: the dim light it hangs a few meters ahead of
                // you passed within a meter of where a lamp post's light would be, was taken for it and moved into
                // the post, and the post went dark for those few steps (the user, 8090, November 2026)
                if (g.Dynamic) {
                    continue;
                }

                var dx = g.East - east;
                var dy = g.North - north;
                var dz = g.Height - height;

                if (dx * dx + dy * dy + dz * dz < 1) {
                    return i;
                }
            }

            return -1;
        }

        private static List<PlacedLight> LightsOf(uint block) {
            if (byBlock.TryGetValue(block, out var known)) {
                return known;
            }

            var found = new List<PlacedLight>();
            byBlock[block] = found;
            var cells = UBService.CellDat;
            var portal = UBService.PortalDat;

            if (cells == null || portal == null) {
                byBlock.Remove(block);
                return found;
            }

            var info = cells.ReadFromDat<LandblockInfo>((block << 16) | 0xFFFE);

            if (info == null) {
                return found;
            }

            foreach (var placed in info.Objects) {
                AddLights(found, block, portal, placed.Id, placed.Frame);
                AddFires(found, block, portal, placed.Id, placed.Frame);
            }

            var fromObjects = found.Count;

            foreach (var building in info.Buildings) {
                AddLights(found, block, portal, building.ModelId, building.Frame);
                AddFires(found, block, portal, building.ModelId, building.Frame);
            }

            QueueCells(block, info.NumCells);

            if (found.Count > 0 && loggedBlocks++ < 5) {
                PluginCore.LogFile($"[lamps] {found.Count} lights of placed objects in landblock {block:X4}, {fromObjects} of them objects', the rest buildings'");

                foreach (var l in found.GetRange(0, Math.Min(8, found.Count))) {
                    PluginCore.LogFile($"[lamps]   at {l.X:0.0} {l.Y:0.0} {l.Z:0.0}, colour {l.Colour:X8}, "
                        + $"intensity {l.Intensity:0.##}, falloff {l.Falloff:0.#}{(l.Fire ? ", fire" : "")}");
                }
            }

            return found;
        }

        private static void AddLights(List<PlacedLight> found, uint block, DatDatabase portal, uint model,
            ACE.DatLoader.Entity.Frame frame) {
            if ((model >> 24) != 0x02) {
                return;
            }

            if (!setups.TryGetValue(model, out var setup)) {
                setup = portal.ReadFromDat<SetupModel>(model);
                setups[model] = setup;
            }

            if (setup?.Lights == null) {
                return;
            }

            foreach (var light in setup.Lights.Values) {
                // where the game puts it: the light's place in the model turned by the object's quaternion
                // (v + 2w(q x v) + 2 q x (q x v))
                var v = light.ViewerSpaceLocation.Origin;
                var q = frame.Orientation;
                var tx = 2 * (q.Y * v.Z - q.Z * v.Y);
                var ty = 2 * (q.Z * v.X - q.X * v.Z);
                var tz = 2 * (q.X * v.Y - q.Y * v.X);
                var x = v.X + q.W * tx + (q.Y * tz - q.Z * ty);
                var y = v.Y + q.W * ty + (q.Z * tx - q.X * tz);
                var z = v.Z + q.W * tz + (q.X * ty - q.Y * tx);
                var (lampX, lampY, lampZ) = InTheLamp(setup, v, x, y, z);
                found.Add(new PlacedLight {
                    Block = block, X = frame.Origin.X + lampX, Y = frame.Origin.Y + lampY, Z = frame.Origin.Z + lampZ,
                    Colour = light.Color, Intensity = light.Intensity, Falloff = light.Falloff, FromModel = true,
                    GameX = frame.Origin.X + x, GameY = frame.Origin.Y + y, GameZ = frame.Origin.Z + z,
                });

                if (loggedPlaces++ < 6) {
                    PluginCore.LogFile($"[lamps] the light of {model:X8} in {block:X4}: offset {v.X:0.00} {v.Y:0.00} "
                        + $"{v.Z:0.00} in the model, {lampX:0.00} {lampY:0.00} {lampZ:0.00} from the object in the lamp "
                        + $"(the model {ModelTop(setup):0.00} m tall, {ModelRadius(setup):0.00} across)");
                }
            }
        }

        private static int loggedPlaces;

        /// <summary>
        /// Where in the lamp a model's light goes, from the object's origin (meters, turned as the object): a light the
        /// model places beyond its own size is a key light shining on it, as the lanterns' at (-2, -2, 2) m, 2.8 m off
        /// the post (the user: "almost every lamp's actual light position is off", November 2026; markers drawn at
        /// each light's place in depthview 5 showed it), so it's taken in over the object's origin, at its height but
        /// no higher than near the model's top. One within the model's size (a lamp on an arm) stays where it is.
        /// </summary>
        private static (float X, float Y, float Z) InTheLamp(SetupModel setup, UtilityBelt.Common.Messages.Types.Vector3 offset, float x, float y,
            float z) {
            var radius = ModelRadius(setup);
            var top = ModelTop(setup);

            if (radius > 0 && offset.X * offset.X + offset.Y * offset.Y <= radius * radius
                && (top <= 0 || offset.Z <= top)) {
                return (x, y, z);
            }

            var height = top > 0 ? Math.Min(offset.Z, top * 0.9f) : offset.Z;
            return (0, 0, Math.Max(0.2f, height));
        }

        /// <summary>How tall a model is, meters (its height, else its sorting sphere's top; 0 if neither).</summary>
        private static float ModelTop(SetupModel setup) {
            if (setup.Height > 0.3f) {
                return setup.Height;
            }

            var sphere = setup.SortingSphere;
            return sphere != null && sphere.Radius > 0 ? sphere.Origin.Z + sphere.Radius : 0;
        }

        /// <summary>How far a model reaches from its origin across the ground, meters (its sorting sphere's).</summary>
        private static float ModelRadius(SetupModel setup) {
            var sphere = setup.SortingSphere;
            return sphere != null ? sphere.Radius + (float)Math.Sqrt(sphere.Origin.X * sphere.Origin.X
                + sphere.Origin.Y * sphere.Origin.Y) : 0;
        }

        /// <summary>Let go at shutdown (a hot reload keeps every build's statics).</summary>
        public static void Clear() {
            byBlock.Clear();
            setups.Clear();
            ClearFires();
        }
    }
}
