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

            VineDistances vines = collisionMap.HasVines ? collisionMap.GetVineDistances(
                state.X, state.Y + (collisionMap.JtoolVines && kidUpsidedown ? 4 : 0)) : default;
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

            bool jtool = collisionMap.JtoolVines;
            Input held = Input.Neutral;
            if (jtool)
            {
                held = input & (Input.Left | Input.Right);
                if ((input & Input.Release) == 0) held |= (state.VineInput | input) & Input.Jump;
            }

            // mutate state variables here:
            //step event:
            beginningOfStepEvent:
            int h = (input & Input.Left) == Input.Left ? -1 : 0;
            h = (input & Input.Right) == Input.Right ? 1 : h;
            var vines = usePreparedContext ? context.Vines : collisionMap.GetVineDistances(
                x, y + (jtool && kidUpsidedown ? 4 : 0));
            bool facingRight = (flags & Bools.FacingRight) != 0;
            var left = vines.Left(facingRight);
            var right = vines.Right(facingRight);
            bool free = usePreparedContext ? context.VineSpaceFree :
                PlaceFree(x, y + (globalGravInverted ? -1 : 1), globalGravInverted, collisionMap);
            bool onLeft = free && left != VineDistance.FAR;
            bool onRight = free && right != VineDistance.FAR;
            if (jtool)
            {
                // A held direction on a sticky vine leaves hspeed unchanged until a fresh press.
                if (h != 0 && !onLeft && !onRight)
                    flags = h > 0 ? flags | Bools.FacingRight : flags & ~Bools.FacingRight;
                hSpeed = (h == -1 && onRight || h == 1 && onLeft) ? state.VineSpeed : h * PhysicsParams.WALKING_SPEED;
            }
            else
            {
                if (h != 0 && right != VineDistance.EDGE && left is VineDistance.CORNER or VineDistance.FAR)
                    flags = h > 0 ? flags | Bools.FacingRight : flags & ~Bools.FacingRight;
                facingRight = (flags & Bools.FacingRight) != 0;
                left = vines.Left(facingRight);
                right = vines.Right(facingRight);
                if (h == -1 && right != VineDistance.EDGE || h == 1 && left is VineDistance.CORNER or VineDistance.FAR)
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
            if (jtool)
            {
                if (onLeft || onRight)
                {
                    flags = onRight ? flags & ~Bools.FacingRight : flags | Bools.FacingRight;
                    vSpeed = 2 * vspeedDirection;
                    Input pressed = input & ~state.VineInput;
                    if ((onLeft && (pressed & Input.Right) != 0) || (onRight && (pressed & Input.Left) != 0))
                    {
                        bool boost = (held & Input.Jump) != 0;
                        hSpeed = (onRight ? -1 : 1) * (boost ? 15 : PhysicsParams.WALKING_SPEED);
                        if (boost) vSpeed = -9 * vspeedDirection;
                    }
                }
            }
            else if (free)
            {
                // Legacy automatic vine jump, including facing-dependent reach.
                if (left != VineDistance.FAR)
                {
                    flags |= Bools.FacingRight;
                    vSpeed = (h == 1 ? -9 : 2) * vspeedDirection;
                    if (h == 1) hSpeed = 15;
                }
                if (right == VineDistance.EDGE)
                {
                    flags &= ~Bools.FacingRight;
                    vSpeed = (h == -1 ? -9 : 2) * vspeedDirection;
                    if (h == -1) hSpeed = -15;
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
            // In Jtool order 125643, resolve a platform before testing the
            // killer at the new position. The legacy order follows the enum.
            while (collisionTypes != CollisionType.None)
            {
                CollisionType currentCollision = collisionMap.HighestPriority(collisionTypes);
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
                        
                        int offset = kidUpsidedown && collisionMap.JtoolPhysics ? 4 : 0;
                        Object? platform = collisionMap.GetCollidingPlatform(x, y + offset, minInstanceNum);
                        while (platform != null)
                        {
                            if (kidUpsidedown)
                            {
                                if (y - vSpeed / 2 >= platform.Y + 15)
                                {
                                    y = platform.Y + (collisionMap.JtoolPhysics ? 24 : 23);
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
                            platform = collisionMap.GetCollidingPlatform(x, y + offset, minInstanceNum);
                        }
                        break;
                    case CollisionType.GravityArrowUp:
                    case CollisionType.GravityArrowDown:
                        bool invert = currentCollision == CollisionType.GravityArrowUp;
                        if (!collisionMap.JtoolPhysics)
                        {
                            flags = invert ? flags | Bools.InvertedGravity : flags & ~Bools.InvertedGravity;
                        }
                        else if (kidUpsidedown != invert)
                        {
                            const Bools gravityFlags = Bools.InvertedGravity | Bools.ParentInvertedGravity;
                            kidUpsidedown = invert;
                            flags = (invert ? flags | gravityFlags : flags & ~gravityFlags) | Bools.CanDJump;
                            y = physics.Store(y + (invert ? -4 : 4));
                            vSpeed = 0;
                        }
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
                CollisionType remaining = currentCollision - 1;
                if (currentCollision == CollisionType.Platform && collisionMap.JtoolPhysics)
                    remaining |= CollisionType.Killer;
                if ((x, y) != (currentX, currentY))
                {
                    collisionTypes = collisionMap.GetCollisionTypes<TTiming>(x, y, kidUpsidedown, state.AppleTick);
                    (currentX, currentY) = (x, y);
                }
                collisionTypes &= remaining;
            }

            next = new State { X = x, Y = y, VSpeed = vSpeed, Flags = flags,
                VineInput = jtool ? collisionMap.VineKeys(x, y, flags, held) : Input.Neutral,
                AppleTick = TTiming.HasApples ? AppleClock.Next(state.AppleTick) : (byte)0 };
            if ((next.VineInput & (Input.Left | Input.Right)) != 0)
                next = next with { VineSpeed = (int)hSpeed };
            return true;
        }
    }
}
