namespace Jump_Bruteforcer
{
    public enum PhysicsMode { Double, Float32 }

    public static class PhysicsParams
    {
        // Float32 rounds selected Y and vertical speed updates. Collision probes between
        // those writes still use double, including the rollback test against a wall.
        internal static double Store(this PhysicsMode mode, double value) =>
            mode == PhysicsMode.Float32 ? (float)value : value;

        public const double GRAVITY = 0.4, MAX_VSPEED = 9, RELEASE_MULTIPLIER = 0.45, SJUMP_VSPEED = -8.5, DJUMP_VSPEED = -7;
        public const int WALKING_SPEED = 3;
    }
}
