using System;
using System.Runtime.InteropServices;
using Microsoft.DirectX.Direct3D;

namespace Horizon.Ui {
    internal sealed partial class DepthShading {
        private const VertexFormats MarkerFormat = VertexFormats.Transformed | VertexFormats.Diffuse;

        /// <summary>depthview 5's hues by light number (lamps.ps.hlsl's, the number mod 8), packed 0xAARRGGBB.</summary>
        private static readonly int[] MarkerHues = {
            unchecked((int)0xFFFF0000), unchecked((int)0xFF00FF00), unchecked((int)0xFF0000FF),
            unchecked((int)0xFFFFFF00), unchecked((int)0xFFFF00FF), unchecked((int)0xFF00FFFF),
            unchecked((int)0xFFFF8000), unchecked((int)0xFFFFFFFF),
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct MarkerVertex {
            public float X, Y, Z, W;
            public int Colour;
        }

        /// <summary>
        /// A test run's `depthview 5`: a square at each light's place on screen, in its hue, on a black one, so the
        /// lights' places can be checked against the lamps drawn (the user, November 2026: "almost every lamp's actual
        /// light position is off"). Drawn in the shader's loop it took the eight-map lamp shader to 3,454 instruction
        /// slots, at the user's card's limit, so it's drawn here, fixed-function, over everything.
        /// </summary>
        private static void DrawLampMarkers(Device device, float[] constants, int count, float m11, float m22) {
            var viewport = device.Viewport;
            var state = device.RenderState;
            DeviceCalls.UseShaders(device, IntPtr.Zero, IntPtr.Zero);
            device.SetTexture(0, null);
            device.TextureState[0].ColorOperation = TextureOperation.SelectArg1;
            device.TextureState[0].ColorArgument1 = TextureArgument.Diffuse;
            device.TextureState[0].AlphaOperation = TextureOperation.SelectArg1;
            device.TextureState[0].AlphaArgument1 = TextureArgument.Diffuse;
            device.TextureState[1].ColorOperation = TextureOperation.Disable;
            state.AlphaBlendEnable = false;
            state.ZBufferEnable = false;
            state.Lighting = false;
            state.FogEnable = false;
            state.CullMode = Cull.None;
            device.VertexFormat = MarkerFormat;

            for (var i = 0; i < count; i++) {
                var o = PlacesAt + i * 4;
                var z = constants[o + 2];

                if (z < 0.1f) {
                    continue;
                }

                var x = viewport.X + (constants[o] * m11 / z * 0.5f + 0.5f) * viewport.Width;
                var y = viewport.Y + (0.5f - constants[o + 1] * m22 / z * 0.5f) * viewport.Height;
                Square(device, x, y, 9, unchecked((int)0xFF000000));
                Square(device, x, y, 6, MarkerHues[i % 8]);
            }
        }

        private static void Square(Device device, float x, float y, float half, int colour) {
            device.DrawUserPrimitives(PrimitiveType.TriangleStrip, 2, new[] {
                new MarkerVertex { X = x - half, Y = y - half, W = 1, Colour = colour },
                new MarkerVertex { X = x + half, Y = y - half, W = 1, Colour = colour },
                new MarkerVertex { X = x - half, Y = y + half, W = 1, Colour = colour },
                new MarkerVertex { X = x + half, Y = y + half, W = 1, Colour = colour },
            });
        }
    }
}
