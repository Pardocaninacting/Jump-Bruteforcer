using System.Numerics;

namespace Jump_Bruteforcer
{
    [Flags]
    public enum Input:byte
    {
        Neutral = 0,
        Left = 1,
        Right = 2,
        Jump = 4,
        Release = 8,
        // d-trick: A and D shift the horizontal speed by one pixel while standing on a
        // block or platform. Only some engines have this, so it is gated by AllowNudge.
        NudgeLeft = 16,
        NudgeRight = 32
    }

    internal readonly record struct PlayerUpdateContext(
        VineDistances Vines,
        bool OnPlatformCollision,
        CollisionType JumpCollision,
        bool VineSpaceFree);

    public static class Player
    {
        /// <summary>
        /// Enables the A/D nudge (d-trick). Off by default: only some engines have the
        /// mechanic, and enabling it grows the branching factor while the kid is grounded.
        /// </summary>
        public static bool AllowNudge = false;
        private const CollisionType SingleJumpCollisions =
            CollisionType.Solid | CollisionType.Water1 | CollisionType.Platform;
        private const CollisionType AnyJumpCollisions =
            SingleJumpCollisions | CollisionType.Water2 | CollisionType.Water3;

        /// <summary>
        /// Checks the CollisionMap for collision of "type" at (x, y). If there is, return true, else false.
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <param name="type"></param>
        /// <param name="CollisionMap"></param>
        /// <returns></returns>

        private static bool PlaceMeeting(int x, double y, bool kidUpsidedown, CollisionType type, CollisionMap CollisionMap)
        {
            return CollisionMap.GetCollisionTypes(x, y, kidUpsidedown).HasFlag(type);
        }

        private static bool PlaceFree(int x, double y, bool kidUpsidedown, CollisionMap CollisionMap)
        {
            return !PlaceMeeting(x, y, kidUpsidedown, CollisionType.Solid, CollisionMap);
        }



        public static bool IsAlive(PlayerNode? node)
        {
            if (node == null) return false;
            return IsAlive(node.State);
        }

        public static bool IsAlive(State state)
        {
            bool inbounds = state.X is >= 0 and <= Map.WIDTH - 1 & state.Y is >= 0 and <= Map.HEIGHT - 1;
            return inbounds;
        }


        /// <summary>
        /// Runs the GameMaker game loop on a state with the given inputs and CollisionMap and returns a new State. 
        /// </summary>
        /// <param name="state"></param>
        /// <param name="input"></param>
        /// <param name="collisionMap"></param>
        /// <returns></returns>
        /// <exception cref="NotImplementedException"></exception>
        public static State? Update(PlayerNode node, Input input, CollisionMap collisionMap) => Update(node.State, input, collisionMap, node.Physics);

        public static State? Update(State state, Input input, CollisionMap collisionMap, PhysicsMode physics = PhysicsMode.Double)
        {
            PlayerUpdateContext context = PrepareUpdateContext(state, collisionMap);
            State next;
            bool survived = collisionMap.HasApples
                ? TryUpdate<AppleMap>(state, input, collisionMap, context, out next, out _, physics)
                : TryUpdate<StaticMap>(state, input, collisionMap, context, out next, out _, physics);
            return survived ? next : null;
        }

        internal static PlayerUpdateContext PrepareUpdateContext(State state, CollisionMap collisionMap)
        {
            bool globalGravInverted = (state.Flags & Bools.InvertedGravity) == Bools.InvertedGravity;
            bool kidUpsidedown = (state.Flags & Bools.ParentInvertedGravity) == Bools.ParentInvertedGravity;
            int onPlatformOffset = kidUpsidedown ? -4 : 4;
            double checkY = state.Y + (globalGravInverted ? -1 : 1);

            VineDistances vines = collisionMap.HasVines ? collisionMap.GetVineDistances(state.X, state.Y) : default;
            // This probe can only preserve an existing OnPlatform flag.
            bool onPlatformCollision = (state.Flags & Bools.OnPlatform) != 0 && (collisionMap.GetCollisionTypes(
                state.X, state.Y + onPlatformOffset, kidUpsidedown) & CollisionType.Platform) != CollisionType.None;
            CollisionType jumpCollision = collisionMap.GetCollisionTypes(state.X, checkY, kidUpsidedown);
            // These probes only differ on a gravity transition.
            CollisionType vineCollision = globalGravInverted == kidUpsidedown ? jumpCollision
                : collisionMap.GetCollisionTypes(state.X, checkY, globalGravInverted);
            bool vineSpaceFree = (vineCollision & CollisionType.Solid) == CollisionType.None;

            return new PlayerUpdateContext(vines, onPlatformCollision, jumpCollision, vineSpaceFree);
        }

        internal static bool JumpCanChangeState(State state, PlayerUpdateContext context)
        {
            bool globalGravInverted = (state.Flags & Bools.InvertedGravity) != Bools.None;
            bool kidUpsidedown = (state.Flags & Bools.ParentInvertedGravity) != Bools.None;

            // Turning upside down repeats the step event after restoring CanDJump,
            // so Jump can become effective even when it did nothing on the first pass.
            if (globalGravInverted && !kidUpsidedown)
            {
                return true;
            }

            bool keepsOnPlatform = context.OnPlatformCollision &&
                (state.Flags & Bools.OnPlatform) != Bools.None;
            return keepsOnPlatform ||
                (state.Flags & Bools.CanDJump) != Bools.None ||
                (context.JumpCollision & AnyJumpCollisions) != CollisionType.None;
        }

        /// <summary>
        /// Reports whether collision resolution ran this frame. Sharing work between
        /// horizontal variants is only valid when the resolution did not run.
        /// </summary>
        internal static bool TryUpdate<TTiming>(in State state, Input input, CollisionMap collisionMap, in PlayerUpdateContext context,
            out State next, out bool collided, PhysicsMode physics, Action? onAppleBlock = null)
            where TTiming : struct, IMapTiming
        {
            collided = false;
            (int x, double y, double vSpeed, double hSpeed, Bools flags) = (state.X, state.Y, state.VSpeed, 0, state.Flags);
            (int xPrevious, double yPrevious) = (state.X, state.Y);

            //corresponds to global.grav = 1
            bool globalGravInverted = (flags & Bools.InvertedGravity) == Bools.InvertedGravity;
            //corresponds to the player being replaced with the player2 object, which is the upsidedown kid
            bool kidUpsidedown = (state.Flags & Bools.ParentInvertedGravity) == Bools.ParentInvertedGravity; //TODO replace with the correct calculation
            bool usePreparedContext = true;

            // mutate state variables here:
            //step event:
            beginningOfStepEvent:
            int h = (input & Input.Left) == Input.Left ? -1 : 0;
            h = (input & Input.Right) == Input.Right ? 1 : h;
            //vines
            bool facingRight = (flags & Bools.FacingRight) == Bools.FacingRight;
            VineDistance vineLDistanace = usePreparedContext
                ? context.Vines.Left(facingRight)
                : collisionMap.GetVineDistance(x, y, ObjectType.VineLeft, facingRight);
            VineDistance vineRDistance = usePreparedContext
                ? context.Vines.Right(facingRight)
                : collisionMap.GetVineDistance(x, y, ObjectType.VineRight, facingRight);
            if (h != 0)
            {
                if (vineRDistance != VineDistance.EDGE && (vineLDistanace == VineDistance.CORNER || vineLDistanace == VineDistance.FAR))
                {
                    flags = h == 1 ? Bools.FacingRight | flags : ~Bools.FacingRight & flags;
                }
            }

            facingRight = (flags & Bools.FacingRight) == Bools.FacingRight;
            vineLDistanace = usePreparedContext
                ? context.Vines.Left(facingRight)
                : collisionMap.GetVineDistance(x, y, ObjectType.VineLeft, facingRight);
            vineRDistance = usePreparedContext
                ? context.Vines.Right(facingRight)
                : collisionMap.GetVineDistance(x, y, ObjectType.VineRight, facingRight);
            if (h == -1 && vineRDistance != VineDistance.EDGE || h == 1 && (vineLDistanace == VineDistance.CORNER || vineLDistanace == VineDistance.FAR))
            {
                hSpeed = h * PhysicsParams.WALKING_SPEED;
            }
            int onPlatformOffset = kidUpsidedown ? -4 : 4;
            bool onPlatformCollision = usePreparedContext
                ? context.OnPlatformCollision
                : PlaceMeeting(x, y + onPlatformOffset, kidUpsidedown, CollisionType.Platform, collisionMap);
            flags = onPlatformCollision ? flags | (flags & Bools.OnPlatform) : flags & ~Bools.OnPlatform;
            vSpeed = Math.Clamp(vSpeed, -PhysicsParams.MAX_VSPEED, PhysicsParams.MAX_VSPEED);
            //  playerJump
            int vspeedDirection = globalGravInverted ? -1 : 1;
            if ((input & Input.Jump) == Input.Jump)
            {
                double checkOffset = globalGravInverted ? -1 : 1;
                CollisionType jumpCollision = usePreparedContext
                    ? context.JumpCollision
                    : collisionMap.GetCollisionTypes(x, y + checkOffset, kidUpsidedown);

                if ((jumpCollision & SingleJumpCollisions) != CollisionType.None || (flags & Bools.OnPlatform) == Bools.OnPlatform)
                {
                    vSpeed = vspeedDirection * PhysicsParams.SJUMP_VSPEED;
                    flags |= Bools.CanDJump;
                }
                else if ((flags & Bools.CanDJump) == Bools.CanDJump || (jumpCollision & CollisionType.Water2) != CollisionType.None)
                {
                    vSpeed = vspeedDirection * PhysicsParams.DJUMP_VSPEED;
                    flags &= ~Bools.CanDJump;
                }
                else if ((flags & Bools.CanDJump) == Bools.CanDJump || (jumpCollision & CollisionType.Water3) != CollisionType.None)
                {
                    vSpeed = vspeedDirection * PhysicsParams.DJUMP_VSPEED;
                    flags |= Bools.CanDJump;
                }

            }
            //  playerVJump
            if ((input & Input.Release) == Input.Release & (vSpeed < 0 & !globalGravInverted | vSpeed > 0 & globalGravInverted))
            {
                vSpeed = physics.Store(vSpeed * PhysicsParams.RELEASE_MULTIPLIER);
            }
            //  d-trick: pressing A or D while the kid stands on a block or platform shifts the
            //  horizontal speed by one pixel for this frame. oPlatform and the slide blocks
            //  inherit from oBlock in the engine, so Platform counts as ground here.
            if (AllowNudge && (input & (Input.NudgeLeft | Input.NudgeRight)) != 0)
            {
                int nudgeOffset = globalGravInverted ? -1 : 1;
                CollisionType groundCollision = usePreparedContext ? context.JumpCollision
                    : collisionMap.GetCollisionTypes(x, y + nudgeOffset, kidUpsidedown);
                if ((groundCollision & (CollisionType.Solid | CollisionType.Platform)) != CollisionType.None)
                {
                    if ((input & Input.NudgeLeft) == Input.NudgeLeft) hSpeed -= 1;
                    if ((input & Input.NudgeRight) == Input.NudgeRight) hSpeed += 1;
                }
            }
            //more vines
            int vineOffset = globalGravInverted ? -1 : 1;
            int upsidedownKidVSpeedDirection = globalGravInverted ? -1 : 1;
            if (vineLDistanace != VineDistance.FAR &&
                (usePreparedContext ? context.VineSpaceFree : PlaceFree(x, y + vineOffset, globalGravInverted, collisionMap)))
            {
                vSpeed = 2 * upsidedownKidVSpeedDirection;
                flags |= Bools.FacingRight;
                //simplified physics where you always jump off a vinebecause keyboard_check is unimplemented
                if (h == 1)
                {
                    vSpeed = -9 * upsidedownKidVSpeedDirection;
                    hSpeed = 15;
                }
            }
            if (vineRDistance == VineDistance.EDGE &&
                (usePreparedContext ? context.VineSpaceFree : PlaceFree(x, y + vineOffset, globalGravInverted, collisionMap)))
            {
                vSpeed = 2 * upsidedownKidVSpeedDirection;
                flags &= ~Bools.FacingRight;
                //simplified physics where you always jump off a vinebecause keyboard_check is unimplemented
                if (h == -1)
                {
                    vSpeed = -9 * upsidedownKidVSpeedDirection;
                    hSpeed = -15;
                }
            }
            //global.grav
            if ((state.Flags & Bools.InvertedGravity) == Bools.InvertedGravity)
            {
                flags |= Bools.ParentInvertedGravity;
            }
            if (globalGravInverted& !kidUpsidedown)
            {
                y -= 4;
                (xPrevious, yPrevious) = (x, y);
                vSpeed = 0;
                hSpeed = 0;
                Bools facingDirection = Bools.FacingRight & flags;
                Bools invertedGravity = Bools.InvertedGravity & flags;
                // The step event restarts but the key state is global and survives the flip.
                Bools jumpReleased = Bools.JumpReleased & flags;
                flags = facingDirection | invertedGravity | jumpReleased | Bools.CanDJump;
                kidUpsidedown = true;
                usePreparedContext = false;
                goto beginningOfStepEvent;
            }
            if (!globalGravInverted & kidUpsidedown)
            {
                y += 4;
                (xPrevious, yPrevious) = (x, y);
                vSpeed = 0;
                hSpeed = 0;
                Bools facingDirection = Bools.FacingRight & flags;
                Bools invertedGravity = Bools.InvertedGravity & flags;
                Bools jumpReleased = Bools.JumpReleased & flags;
                flags = facingDirection | invertedGravity | jumpReleased | Bools.CanDJump;
                kidUpsidedown = false;
            }


            //apply friction, gravity, hspeed/vspeed:
            double gravity = kidUpsidedown ? -PhysicsParams.GRAVITY : PhysicsParams.GRAVITY;
            vSpeed = physics == PhysicsMode.Float32 ? (float)vSpeed + (float)gravity : vSpeed + gravity;
            x += (int)hSpeed;
            y = physics.Store(y + vSpeed);
            //collision event
            var collisionTypes = collisionMap.GetCollisionTypes<TTiming>(x, y, kidUpsidedown, state.AppleTick);
            collided = collisionTypes != CollisionType.None;
            (var currentX, var currentY) = (x,  y);
            int minInstanceNum = 0;
            CollisionType currentCollision = (CollisionType)CollisionMap.UnsetAllBitsExceptMSB((int)collisionTypes);
            while (currentCollision > CollisionType.None)
            {
                switch (currentCollision)
                {
                    case CollisionType.Solid:
                        (x, y) = (xPrevious, yPrevious);
                        if (!PlaceFree(x + (int)hSpeed, y, kidUpsidedown, collisionMap))
                        {
                            int sign = Math.Sign(hSpeed);
                            if (sign != 0)
                            {
                                while (PlaceFree(x + sign, y, kidUpsidedown, collisionMap))
                                {
                                    x += sign;
                                }
                                hSpeed = 0;
                            }
                        }
                        if (!PlaceFree(x, y + vSpeed, kidUpsidedown, collisionMap))
                        {
                            int sign = Math.Sign(vSpeed);
                            if (sign != 0)
                            {
                                flags |= sign == vspeedDirection ? Bools.CanDJump : Bools.None;
                                while (Math.Abs(vSpeed) >= 1 && PlaceFree(x, y + sign, kidUpsidedown, collisionMap))
                                {
                                    y += sign;
                                    vSpeed -= sign;
                                }
                                vSpeed = 0;
                            }

                        }
                        if (!PlaceFree(x + (int)hSpeed, y + vSpeed, kidUpsidedown, collisionMap))
                        {
                            hSpeed = 0;
                        }
                        x += (int)hSpeed;
                        y = physics.Store(y + vSpeed);
                        if (!PlaceFree(x, y, kidUpsidedown, collisionMap))
                        {
                            (x, y) = (xPrevious, yPrevious);
                        }

                        break;

                    case CollisionType.Killer:
                        if (TTiming.HasApples && onAppleBlock != null)
                        {
                            byte other = AppleClock.IsB(state.AppleTick) ? (byte)0 : (byte)AppleClock.Hold;
                            if ((collisionMap.GetCollisionTypes(x, y, kidUpsidedown, other) & CollisionType.Killer) == 0)
                                onAppleBlock();
                        }
                        next = default;
                        return false;
                    case CollisionType.Platform:
                        
                        Object? platform = collisionMap.GetCollidingPlatform(x, y, minInstanceNum);
                        while (platform != null)
                        {
                            if (kidUpsidedown)
                            {
                                if (y - vSpeed / 2 >= platform.Y + 15)
                                {
                                    y = platform.Y + 23;
                                    vSpeed = 0;
                                    flags |= Bools.CanDJump;
                                    flags |= Bools.OnPlatform;

                                }
                            }
                            else
                            {
                                if (y - vSpeed / 2 <= platform.Y)
                                {
                                    y = platform.Y - 9;
                                    vSpeed = 0;
                                    flags |= Bools.CanDJump;
                                    flags |= Bools.OnPlatform;

                                }
                            }

                            minInstanceNum = platform.instanceNum + 1;
                            platform = collisionMap.GetCollidingPlatform(x, (int)Math.Round(y), minInstanceNum);
                        }
                        break;
                    case CollisionType.GravityArrowUp:
                        flags |= Bools.InvertedGravity;
                        break;
                    case CollisionType.GravityArrowDown:
                        flags &= ~Bools.InvertedGravity;
                        break;
                    case CollisionType.Water1:
                    case CollisionType.Water3:
                        flags |= Bools.CanDJump;
                        vSpeed = kidUpsidedown ? Math.Max(-2, vSpeed) : Math.Min(2, vSpeed);
                        break;
                    case CollisionType.Water2:
                    case CollisionType.CatharsisWater:
                        vSpeed = kidUpsidedown ? Math.Max(-2, vSpeed) : Math.Min(2, vSpeed);
                        break;

                }
                if ((x,y) != (currentX, currentY))
                {
                    //update the collision types we'll check for on this frame
                    CollisionType nextCollisionTypes = collisionMap.GetCollisionTypes<TTiming>(x, y, kidUpsidedown, state.AppleTick);
                    currentCollision = (CollisionType)CollisionMap.UnsetAllBitsExceptMSB((int)nextCollisionTypes % (int)currentCollision);
                    if (currentCollision == CollisionType.None)
                        break;
                    (currentX, currentY) = (x, y);
                }
                else
                {
                    currentCollision = (CollisionType)CollisionMap.UnsetAllBitsExceptMSB((int)collisionTypes % (int)currentCollision);
                }
                
            }

            next = new State { X = x, Y = y, VSpeed = vSpeed, Flags = flags,
                AppleTick = TTiming.HasApples ? AppleClock.Next(state.AppleTick) : (byte)0 };
            return true;
        }
    }
}
