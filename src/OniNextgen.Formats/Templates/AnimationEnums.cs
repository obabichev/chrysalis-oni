namespace OniNextgen.Formats.Templates;

// Names match OniSplit's enums (`OniSplit.exe -help enums`), so XML exports compare by name.

/// <summary>TRAM animation type (also used for attack hit types and throw targets).</summary>
public enum AnimationType : ushort
{
    None = 0, Anything = 1, Walk = 2, Run = 3, Slide = 4, Jump = 5, Stand = 6, StandingTurnLeft = 7,
    StandingTurnRight = 8, RunBackwards = 9, RunSidestepLeft = 10, RunSidestepRight = 11, Kick = 12,
    WalkSidestepLeft = 13, WalkSidestepRight = 14, WalkBackwards = 15, Stance = 16, Crouch = 17, JumpForward = 18,
    JumpBackward = 19, JumpLeft = 20, JumpRight = 21, Punch = 22, Block = 23, Land = 24, Fly = 25, KickForward = 26,
    KickLeft = 27, KickRight = 28, KickBack = 29, KickLow = 30, PunchForward = 31, PunchLeft = 32, PunchRight = 33,
    PunchBack = 34, PunchLow = 35, Kick2 = 36, Kick3 = 37, Punch2 = 38, Punch3 = 39, LandForward = 40,
    LandRight = 41, LandLeft = 42, LandBack = 43, PPK = 44, PKK = 45, PKP = 46, KPK = 47, KPP = 48, KKP = 49,
    PK = 50, KP = 51, PunchHeavy = 52, KickHeavy = 53, PunchForwardHeavy = 54, KickForwardHeavy = 55,
    AimingOverlay = 56, HitOverlay = 57, CrouchRun = 58, CrouchWalk = 59, CrouchRunBackwards = 60,
    CrouchWalkBackwards = 61, CrouchRunSidestepLeft = 62, CrouchRunSidestepRight = 63, CrouchWalkSidestepLeft = 64,
    CrouchWalkSidestepRight = 65, RunKick = 66, RunPunch = 67, RunBackPunch = 68, RunBackKick = 69,
    SidestepLeftKick = 70, SidestepLeftPunch = 71, SidestepRightKick = 72, SidestepRightPunch = 73, Prone = 74,
    Flip = 75, HitHead = 76, HitBody = 77, HitFoot = 78, KnockdownHead = 79, KnockdownBody = 80, KnockdownFoot = 81,
    HitCrouch = 82, KnockdownCrouch = 83, HitFallen = 84, HitHeadBehind = 85, HitBodyBehind = 86,
    HitFootBehind = 87, KnockdownHeadBehind = 88, KnockdownBodyBehind = 89, KnockdownFootBehind = 90,
    HitCrouchBehind = 91, KnockdownCrouchBehind = 92, Idle = 93, Taunt = 94, Throw = 95, Thrown1 = 96, Thrown2 = 97,
    Thrown3 = 98, Thrown4 = 99, Thrown5 = 100, Thrown6 = 101, Special1 = 102, Special2 = 103, Special3 = 104,
    Special4 = 105, ThrowForwardPunch = 106, ThrowForwardKick = 107, ThrowBackwardPunch = 108,
    ThrowBackwardKick = 109, RunThrowForwardPunch = 110, RunThrowBackwardPunch = 111, RunThrowForwardKick = 112,
    RunThrowBackwardKick = 113, Thrown7 = 114, Thrown8 = 115, Thrown9 = 116, Thrown10 = 117, Thrown11 = 118,
    Thrown12 = 119, StartleLeft = 120, StartleRight = 121, Sit = 122, StandSpecial = 123, Act = 124, Kick3Fw = 125,
    HitFootOuch = 126, HitJewels = 127, Thrown13 = 128, Thrown14 = 129, Thrown15 = 130, Thrown16 = 131,
    Thrown17 = 132, PPKK = 133, PPKKK = 134, PPKKKK = 135, LandHard = 136, LandHardForward = 137,
    LandHardRight = 138, LandHardLeft = 139, LandHardBack = 140, LandDead = 141, CrouchTurnLeft = 142,
    CrouchTurnRight = 143, CrouchForward = 144, CrouchBack = 145, CrouchLeft = 146, CrouchRight = 147,
    GetupKickBack = 148, AutopistolRecoil = 149, PhaseRifleRecoil = 150, PhaseStreamRecoil = 151,
    SuperballRecoil = 152, VandegrafRecoil = 153, ScramCannonRecoil = 154, MercuryBowRecoil = 155,
    ScreamerRecoil = 156, PickupObject = 157, PickupPistol = 158, PickupRifle = 159, Holster = 160,
    DrawPistol = 161, DrawRifle = 162, Punch4 = 163, ReloadPistol = 164, ReloadPhaseRifle = 165,
    ReloadPhaseStream = 166, ReloadSuperball = 167, ReloadVandegraf = 168, ReloadScramCannon = 169,
    ReloadMercuryBow = 170, ReloadScreamer = 171, PfPf = 172, PfPfPf = 173, PlPl = 174, PlPlPl = 175, PrPr = 176,
    PrPrPr = 177, PbPb = 178, PbPbPb = 179, PdPd = 180, PdPdPd = 181, KfKf = 182, KfKfKf = 183, KlKl = 184,
    KlKlKl = 185, KrKr = 186, KrKrKr = 187, KbKb = 188, KbKbKb = 189, KdKd = 190, KdKdKd = 191, StartleLt = 192,
    StartleRt = 193, StartleBk = 194, StartleFw = 195, Console = 196, ConsoleWalk = 197, Stagger = 198, Watch = 199,
    ActNo = 200, ActYes = 201, ActTalk = 202, ActShrug = 203, ActShout = 204, ActGive = 205, RunStop = 206,
    WalkStop = 207, RunStart = 208, WalkStart = 209, RunBackwardsStart = 210, WalkBackwardsStart = 211, Stun = 212,
    StaggerBehind = 213, Blownup = 214, BlownupBehind = 215, OneStepStop = 216, RunSidestepLeftStart = 217,
    RunSidestepRightStart = 218, Powerup = 219, FallingFlail = 220, ConsolePunch = 221, TeleportIn = 222,
    TeleportOut = 223, NinjaFireball = 224, NinjaInvisible = 225, PunchRifle = 226, PickupObjectMid = 227,
    PickupPistolMid = 228, PickupRifleMid = 229, Hail = 230, MuroThunderbolt = 231, HitOverlayAI = 232,
}

/// <summary>TRAM character state (from state, to state, shortcut state).</summary>
public enum AnimationState : ushort
{
    None = 0, Anything = 1, RunningLeftDown = 2, RunningRightDown = 3, Sliding = 4, WalkingLeftDown = 5,
    WalkingRightDown = 6, Standing = 7, RunStart = 8, RunAccel = 9, RunSidestepLeft = 10, RunSidestepRight = 11,
    RunSlide = 12, RunJump = 13, RunJumpLand = 14, RunBackStart = 15, RunningBackRightDown = 16,
    RunningBackLeftDown = 17, FallenBack = 18, Crouch = 19, RunningUpstairRightDown = 20,
    RunningUpstairLeftDown = 21, SidestepLeftLeftDown = 22, SidestepLeftRightDown = 23, SidestepRightLeftDown = 24,
    SidestepRightRightDown = 25, SidestepRightJump = 26, SidestepLeftJump = 27, JumpForward = 28, JumpUp = 29,
    RunBackSlide = 30, LieBack = 31, SsLtStart = 32, SsRtStart = 33, WalkingSidestepLeft = 34, CrouchWalk = 35,
    WalkingSidestepRight = 36, Flying = 37, Falling = 38, FlyingForward = 39, FallingForward = 40, FlyingBack = 41,
    FallingBack = 42, FlyingLeft = 43, FallingLeft = 44, FlyingRight = 45, FallingRight = 46, CrouchStart = 47,
    WalkingBackLeftDown = 48, WalkingBackRightDown = 49, FallenFront = 50, SidestepLeftStart = 51,
    SidestepRightStart = 52, Sit = 53, PunchLow = 54, StandSpecial = 55, Acting = 56, CrouchRunLeft = 57,
    CrouchRunRight = 58, CrouchRunBackLeft = 59, CrouchRunBackRight = 60, Blocking1 = 61, Blocking2 = 62,
    Blocking3 = 63, CrouchBlocking1 = 64, Gliding = 65, WatchIdle = 66, Stunned = 67, Powerup = 68,
    Thunderbolt = 69,
}

[Flags]
public enum AnimationFlags : uint
{
    None = 0,
    RuntimeLoaded = 0x1, Invulnerable = 0x2, BlockHigh = 0x4, BlockLow = 0x8, Attack = 0x10, DropWeapon = 0x20,
    InAir = 0x40, Atomic = 0x80, NoTurn = 0x100, AttackForward = 0x200, AttackLeft = 0x400, AttackRight = 0x800,
    AttackBackward = 0x1000, Overlay = 0x2000, DontInterpolateVelocity = 0x4000, ThrowSource = 0x8000,
    ThrowTarget = 0x10000, RealWorld = 0x20000, DoAim = 0x40000, DontAim = 0x80000, CanPickup = 0x100000,
    Aim360 = 0x200000, DisableShield = 0x400000, NoAIPickup = 0x800000,
}

/// <summary>Animation variant (OniSplit spells it "Varient"); None = the plain variant.</summary>
[Flags]
public enum AnimationVarient : ushort
{
    None = 0,
    Sprint = 0x100, Combat = 0x200, Shoulder = 0x400, RightPistol = 0x800, LeftPistol = 0x1000, RightRifle = 0x2000,
    LeftRifle = 0x4000, Panic = 0x8000,
}

public enum AnimationDirection : ushort
{
    None = 0, Forward = 1, Backward = 2, Left = 3, Right = 4,
}

[Flags]
public enum AttackFlags : uint
{
    None = 0, Unblockable = 0x1, High = 0x2, Low = 0x4, HalfDamage = 0x8,
}

[Flags]
public enum FootstepType : ushort
{
    None = 0, Left = 0x1, Right = 0x2,
}
