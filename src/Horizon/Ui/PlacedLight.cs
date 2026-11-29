namespace Horizon.Ui {
    /// <summary>A light the dats place (PlacedLights), in its landblock's meters.</summary>
    internal struct PlacedLight {
        /// <summary>The landblock, 0xXXYY.</summary>
        public uint Block;

        public float X;
        public float Y;
        public float Z;

        /// <summary>0xRRGGBB, unused for a fire, which takes the fires' warm colour and flicker.</summary>
        public uint Colour;

        public float Intensity;
        public float Falloff;

        /// <summary>A surface painted with fire (PlacedLights.Fires.cs): warm and flickering, as FireLights' fires.</summary>
        public bool Fire;

        /// <summary>A fire's flicker phase, so no two flicker together.</summary>
        public int Seed;

        /// <summary>In a building's or dungeon's cell (a hearth), lit by the plugin only through a shadow map.</summary>
        public bool Indoor;

        /// <summary>
        /// Where the game puts this light (a model's light, not a fire): the object's frame and the light's offset in
        /// the model, which for the lanterns is (-2, -2, 2) m, off to the side, while X, Y, Z are in the lamp itself.
        /// </summary>
        public bool FromModel;

        public float GameX;
        public float GameY;
        public float GameZ;
    }
}
