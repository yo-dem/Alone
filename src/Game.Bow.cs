using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Shader = Alone.Rendering.Shader;

namespace Alone;

/// <summary>
/// The bow (21 October 2026, the user's wish to try one; key 4): held in the right hand (the left until 24 October), the left
/// button draws it with the pack's clips (`Ranged_Bow_Draw`, then `Ranged_Bow_Aiming_Idle` held, then
/// `Ranged_Bow_Release`), the character facing where the player looks; let go, the arrow flies to
/// the point in the middle of the screen, straight (gravity only brings it down: <see cref="Arrows.Aim"/>), faster and
/// harder the more it was drawn. The quiver holds <see cref="Arrows.QuiverSize"/>: with it empty the
/// bow does not draw; the arrows stuck about glow and are gathered back passing by them.
/// </summary>
public sealed partial class Game
{
    private readonly BowDraw _bow = new();
    private readonly Arrows _arrows = new();
    private readonly List<ArrowView> _arrowViews = new();
    private Vector3 _bowAim; // (where an arrow loosed now would go: the cross)
    // The arrows are drawn in the model's own colours, with no light of their own: as large as
    // Minecraft's they are seen well enough (22 October 2026, the user: "Non serve sia luminescente.
    // E' abbastanza grande da poterla vedere"; the same day they had glowed whole in a pale cyan,
    // brighter stuck, lighting round them, and before that each in a random colour). In flight each
    // leaves a streak through the places its point went, kept ArrowTrailSeconds (SlashRenderer;
    // "E' ammessa la scia luminosa mentre viaggiano"; white-gold burning to orange looked like fire).
    private const float ArrowTrailSeconds = 0.25f;
    private readonly Dictionary<int, List<(double At, Vector3 Place)>> _arrowTrails = new();
    private readonly List<IReadOnlyList<SlashRenderer.GlowPoint>> _arrowStreaks = new();
    private IReadOnlyList<IReadOnlyList<SlashRenderer.GlowPoint>> _arrowStreaksNow = [];
    private const float ArrowGatherHeight = 0.7f; // (metres over the feet: where the arrows gathered fly to)
    private bool _bowAimHeld; // (the drawing's clip played through: the aim is held)
    private const float AimFarthest = 90f; // (metres: past that the arrow aims at the sky's point that far)
    private const float NockedAfter = 0.3f; // (seconds into the drawing: from then the arrow shows on the string)
    // (The pack's clips mirrored: the bow in the right hand, the left drawing the string; 24 October
    // 2026, "l'arco deve essere nella mano sinistra e non nella destra... Era meglio a destra ma a questo
    // punto dovremmo specchiare l'animazione quando non si è in prima persona": the bow through the eyes
    // was liked on the right, so the character holds it there too. Until then the clips as they come,
    // the bow in the left hand.)
    private static readonly SkinnedAnimalRenderer.Blow BowDrawBlow = new("Ranged_Bow_Draw" + SkinnedAnimalRenderer.Mirror, 0f, 1f, BowDraw.PoseSeconds);
    private static readonly SkinnedAnimalRenderer.Blow BowAimBlow = new("Ranged_Bow_Aiming_Idle" + SkinnedAnimalRenderer.Mirror, 0f, 1.83f, 1.83f);
    private static readonly SkinnedAnimalRenderer.Blow BowReleaseBlow = new("Ranged_Bow_Release" + SkinnedAnimalRenderer.Mirror, 0f, 1.33f, 0.6f);

    /// <summary>Whether the aim is held (the drawing's clip done, the button still down): its clip loops.</summary>
    private bool BowAiming => _bow.Drawing && _bowAimHeld;

    // How the bow sits in the left hand: as the pack holds it while drawing and loosing (upright,
    // its belly ahead), otherwise carried ahead and a little up (the hand hangs a third of a metre
    // off the ground: upright, the bow went into it), turned between the two in a moment.
    private float _bowRaised;
    // (Worked out for the left hand; in the right, its mirror: the hand's frame turned across its X as the
    // mirrored clips turn it, and the bow across its own thickness, its Y, where it is symmetric: so the
    // bow in the right hand is the left one's seen in a mirror, a turn and no mirrored model.)
    private Matrix4x4 BowCarried
    {
        get
        {
            float raised = _bowRaised * _bowRaised * (3f - 2f * _bowRaised);
            return Matrix4x4.CreateRotationZ(BowRoll * (1f - raised)) * AcrossThickness * BowFacing
                * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(BowAtRest, Quaternion.Identity, raised)) * AcrossHand;
        }
    }
    // (At rest the bow also turned round its length, its plane leaning off the arm: upright, the string
    // went through the forearm above the hand, the user saw (24 October 2026); at 0.7 it went into the face while running.)
    private const float BowRoll = 0.55f;
    private static readonly Matrix4x4 AcrossThickness = Matrix4x4.CreateScale(1f, -1f, 1f), AcrossHand = Matrix4x4.CreateScale(-1f, 1f, 1f);
    private const string BowHandBone = "handslot.r", StringHandBone = "handslot.l";
    // (The model's string is on its -X side, the belly with the limbs on +X: turned half round its
    // length, the string comes to the archer; without it the bow was held the wrong way round, the user saw.)
    private static readonly Matrix4x4 BowFacing = Matrix4x4.CreateRotationZ(MathF.PI);
    // (Carried: the bow's length, its model's Z, ahead and BowTilt up in the hand's frame at rest (its X
    // up, its Y ahead); the grip is the bow's middle, so the back half stays off the ground.)
    // Its plane upright along the side, the belly down and ahead, the string up: seen in profile, clear
    // of the legs (with the belly out to the side, the string went through them, the user saw), the
    // arm a little out (BowArmOut, round the shoulder's ahead: the hand 0.15 farther from the body).
    private const float BowTilt = 5f * MathF.PI / 180f, BowArmOut = 0.3f;
    private static readonly Quaternion BowAtRest = Quaternion.CreateFromRotationMatrix(new Matrix4x4(
        MathF.Cos(BowTilt), -MathF.Sin(BowTilt), 0f, 0f,
        0f, 0f, -1f, 0f,
        MathF.Sin(BowTilt), MathF.Cos(BowTilt), 0f, 0f,
        0f, 0f, 0f, 1f));

    private static readonly string? TestBow = Environment.GetEnvironmentVariable("ALONE_BOW");
    private bool _testBowSet;
    private static readonly string? TestSword = Environment.GetEnvironmentVariable("ALONE_SWORD");
    private bool _testSwordSet;
    private bool TestBowSight => TestBow?.EndsWith('z') == true && _testBowSet; // (ALONE_BOW=1z, 2z: in the bow's sight, as the right button held)
    private const float TestBowSide = 1.35f; // (radians the camera is turned round the character for ALONE_BOW=1s, 2s)

    private void UpdateBow(float dt, bool playing)
    {
        // (Test view, ALONE_BOW: once the opening is over, through the eyes with the bow in hand; 2, drawn and held; 1b, 2b, from behind; 1s, 2s, from the right side.)
        if (TestBow is not null && !_testBowSet && IntroOver) { _testBowSet = true; _eyesChosen = !TestBow.EndsWith('b') && !TestBow.EndsWith('s') && !TestBow.EndsWith('z'); _carried.Hold(Weapon.Bow); }
        if (TestBow?.EndsWith('s') == true && _testBowSet) _orbitYaw = TestBowSide;
        // (ALONE_SWORD: through the eyes with the sword in hand, once the opening is over.)
        if (TestSword is not null && !_testSwordSet && IntroOver) { _testSwordSet = _eyesChosen = true; _carried.Hold(Weapon.Sword); }
        bool held = _mouseCaptured && _input.Mice.Any(m => m.IsButtonPressed(MouseButton.Left)) || TestBow?.StartsWith('2') == true && _testBowSet && _shown == Chosen && !Stowing; // (pressed once the bow is in hand: pressed before, it is not drawn)
        playing |= TestBow?.StartsWith('2') == true && _testBowSet; // (shot from a window without the mouse)
        bool enabled = playing && !_vitals.Dead && _carried.Held == Weapon.Bow && !Stowing && _shown == Chosen
            && _hands.EatProgress is null && !_player.Swimming && _arrows.Quiver > 0;
        bool wasDrawing = _bow.Drawing;
        bool scoping = Scoping;
        _bow.Update(dt, held, enabled, scoping);
        if (_carried.Held == Weapon.Bow) _bowAim = BowAimPoint(); // (only the bow uses it: it tests the trunks on the way)
        if (_bow.Started)
        {
            _bowAimHeld = false;
            _cat.ReleasePose();
            _cat.StrikeSpeed = 1f;
            _cat.Strike([BowDrawBlow], through: true, replace: true);
        }
        else if (_bow.Drawing && !_bowAimHeld && _bow.DrawnFor >= BowDrawBlow.Seconds)
        {
            _bowAimHeld = true;
            _cat.StrikeHeld = true;
            _cat.Strike([BowAimBlow], replace: true);
        }
        if (_bow.Loosed)
        {
            // (In the sight or through the eyes, from just under the eyes along the view: the arrow goes
            // down the middle of the screen; the hand from behind is not where the bow is seen then.)
            // (Pressed to a wall, it leaves on this side of it.)
            bool eyes = scoping || ThroughEyes;
            var look = eyes ? _player.LookDirection : ViewLook(ViewEye());
            var from = eyes ? EyesAt + look * 0.5f - Vector3.UnitY * 0.08f : ArrowFrom();
            if (eyes && _ground.Architecture(EyesAt, from) is { } close) from = close - look * 0.05f;
            var velocity = Arrows.Aim(from, _bowAim, _bow.ArrowSpeed, look);
            _arrows.Loose(from, velocity, _bow.Damage, _bow.Power, scattered: true);
            _bowAimHeld = false;
            _cat.StrikeHeld = false;
            _cat.Strike([BowReleaseBlow], through: true, replace: true);
        }
        else if (wasDrawing && !_bow.Drawing) { _bowAimHeld = false; _cat.StrikeHeld = false; _cat.CancelStrike(); }
        _bowRaised = Math.Clamp(_bowRaised + (_bow.Drawing || _carried.Held == Weapon.Bow && _cat.StrikeProgress >= 0f ? dt : -dt) / 0.2f, 0f, 1f);
        _arrows.HalfLength = ArrowHalf * _cat.UnitScale;
        _arrows.Update(dt, _ground, _treeField, _blocks, _skeletons,
            playing && !_vitals.Dead ? _player.Position + new Vector3(0f, ArrowGatherHeight, 0f) : null, _scene.Shootable, _scene.DoorAt);
        foreach (var (struck, at, blocked) in _arrows.Hits)
        {
            var toMe = new Vector3(_player.Position.X - at.X, 0f, _player.Position.Z - at.Z);
            toMe = toMe.LengthSquared() > 1e-4f ? Vector3.Normalize(toMe) : Vector3.UnitX;
            _sparks.Burst(at, toMe, blocked ? 10 : 16, 0.4f);
            (_flashAt, _flashLeft) = (at, FlashSeconds * 0.7f);
        }
    }

    /// <summary>The streaks behind the arrows in flight this frame (their glow fading with age).</summary>
    private IReadOnlyList<IReadOnlyList<SlashRenderer.GlowPoint>> ArrowStreaks()
    {
        CollectArrows();
        _arrowStreaks.Clear();
        foreach (var a in _arrowViews)
        {
            if (a.Stuck) continue;
            if (!_arrowTrails.TryGetValue(a.Id, out var places)) _arrowTrails[a.Id] = places = new();
            // (The streak starts at the arrow's point, ahead of its place.)
            var point = a.Position + a.Direction * McArrowAhead;
            if (places.Count == 0 || places[^1].At < _time) places.Add((_time, point));
        }
        foreach (var id in _arrowTrails.Keys.ToList())
        {
            var places = _arrowTrails[id];
            places.RemoveAll(p => _time - p.At > ArrowTrailSeconds);
            if (places.Count < 2) { if (places.Count == 0) _arrowTrails.Remove(id); continue; }
            _arrowStreaks.Add(places.Select(p => new SlashRenderer.GlowPoint(p.Place, 1f - (float)(_time - p.At) / ArrowTrailSeconds)).ToArray());
        }
        return _arrowStreaks;
    }

    // The arrows as they are seen: one stuck in a pig (or a rabbit) rides its trunk as the clips roll, pitch and
    // dip it (Pigs keeps it on the pig as it stands and turns; how its body sways is its model's).
    private void CollectArrows()
    {
        _arrows.Collect(_arrowViews);
        for (int i = 0; i < _arrowViews.Count; i++)
        {
            var a = _arrowViews[i];
            if (!a.Stuck || a.Pig == 0) continue;
            Pig? found = null;
            KenneyPetRenderer? model = null;
            foreach (var (herds, its) in _scene.Herds)
                if (herds.Find(a.Pig) is { } p) { (found, model) = (p, its); break; }
            if (found is not { } pig) continue;
            var placed = KenneyPetRenderer.Placed(pig.Position, pig.Heading, pig.Scale, pig.Tilt, pig.Hop);
            if (!Matrix4x4.Invert(placed, out var toModel)) continue;
            var ride = toModel * model!.TrunkSway(pig.Walk, pig.Run, pig.Stride, pig.Eat, pig.EatClip) * placed;
            _arrowViews[i] = a with { Position = Vector3.Transform(a.Position, ride), Direction = Vector3.Normalize(Vector3.TransformNormal(a.Direction, ride)) };
        }
    }

    // Where the bow is held: the right hand.
    private Vector3 BowHand() => _cat.Bone(BowHandBone, CatFeet, _catHeading).Translation;

    // What the middle of the screen looks at: the ground, a wall, a block, a trunk or a skeleton on the way, or the
    // point that far along it (from abreast of the character: nothing between camera and character
    // counts). (Walls met along the line since 1 November 2026, "si conficca in alto su un punto inaccessibile della facciata": until
    // then asked of Ground.Height, whose column stands as high as all a wall, so that near one the view stopped at once, half a metre
    // ahead, just over the arrow's start, and the arrow went straight up.) The arrow leaves the hand, lower and aside of the view, for that point: aimed past a
    // trunk it met the trunk by the hand, at its foot when shot up close (22 October 2026).
    private Vector3 BowAimPoint()
    {
        Vector3 eye = ThroughEyes ? EyesAt : ViewEye(), look = ThroughEyes ? _player.LookDirection : ViewLook(eye);
        float start = ThroughEyes ? 0.5f : MathF.Max(0f, Vector3.Dot(CameraTarget - eye, look)), end = start + AimFarthest;
        for (float d = start; d < end; d += AimTrunkStretch)
        {
            // (The trunks a stretch at a time, the ground and the skeletons every half metre of it.)
            float stretchEnd = MathF.Min(d + AimTrunkStretch, end);
            Vector3? met = _treeField.TrunkHit(eye + look * d, eye + look * stretchEnd);
            float At(Vector3? point) => point is { } q ? Vector3.Dot(q - eye, look) : float.MaxValue;
            if (_ground.Architecture(eye + look * d, eye + look * stretchEnd) is { } wall && At(wall) < At(met)) met = wall;
            if (_blocks.Raycast(eye + look * d, look, stretchEnd - d) is { } block && At(block.Point) < At(met)) met = block.Point;
            for (float e = d; e < stretchEnd; e += 0.5f)
            {
                if (e >= At(met)) return met!.Value;
                var p = eye + look * e;
                if (p.Y <= _ground.Land(p.X, p.Z)) return p;
                if (_skeletons.Nearest(p - new Vector3(0f, 0.9f, 0f), 0.45f) is not null) return p;
            }
            if (met is not null) return met.Value;
        }
        return eye + look * end;
    }

    private const float AimTrunkStretch = 4f; // (metres of the view tested against the trunks at once)

    // Where the arrow leaves: the bow hand, or, the character pressed to a trunk with the hand in it,
    // just short of the trunk on the way from the chest.
    private Vector3 ArrowFrom()
    {
        Vector3 hand = BowHand(), chest = CameraTarget;
        if (_treeField.TrunkHit(chest, hand) is not { } met) return hand;
        var back = chest - met;
        return back.LengthSquared() > 1e-6f ? met + Vector3.Normalize(back) * 0.05f : chest;
    }

    /// <summary>The arrows in flight and stuck, and the one on the string while the bow is drawn.</summary>
    private void DrawArrows(Shader shader)
    {
        float size = _cat.UnitScale;
        CollectArrows();
        foreach (var a in _arrowViews)
        {
            // In a pig, and gathered from one, it stays as it was ("nel maialino lasciala normale"; gathered,
            // it was drawn as from the ground, very large of a sudden).
            if (a.Pig != 0) { _arrowModel.Draw(shader, ArrowPlaced(a.Position, a.Direction, size)); continue; }
            // Flying, or stuck in the ground or a trunk: Minecraft's arrow (McArrow...), its place where
            // the flight puts it (stuck, McArrowBack short of where it struck), shaking as it sticks.
            var place = a.Stuck ? a.Position - a.Direction * (Arrows.Sink + McArrowBack) : a.Position;
            var way = a.Direction;
            float shake = McArrowShake - a.StuckFor * 20f; // (ticks of the shake left)
            if (a.Stuck && shake > 0f)
            {
                // (About the arrow's place, across it in the upright plane through it, as Minecraft turns its model.)
                var across = Vector3.Cross(way, Vector3.UnitY);
                across = across.LengthSquared() > 1e-4f ? Vector3.Normalize(across) : Vector3.UnitX;
                way = Vector3.Normalize(Vector3.Transform(way, Quaternion.CreateFromAxisAngle(across, -MathF.Sin(shake * 3f) * shake * MathF.PI / 180f)));
            }
            _arrowModel.Draw(shader, ArrowPlaced(place + way * (McArrowAhead - McArrowLength / 2f), way, McArrowLength / (2f * ArrowHalf), McArrowWide / McArrowLength * (2f * ArrowHalf) / ArrowModelWide));
        }
        if (_bow.Drawing && _bow.DrawnFor >= NockedAfter && HeldModel == _bowModel && !ThroughEyes)
        {
            // From the left hand on the string to the bow in the right: the arrow's tail at the string.
            Vector3 nock = _cat.Bone(StringHandBone, CatFeet, _catHeading).Translation, bow = BowHand();
            var along = bow - nock;
            if (along.LengthSquared() > 1e-4f)
            {
                along = Vector3.Normalize(along);
                _arrowModel.Draw(shader, ArrowPlaced(nock + along * (ArrowHalf * size), along, size));
            }
        }
    }

    /// <summary>
    /// The bow through the eyes (24 October 2026, the user: "quando sono in prima persona l'arco non è
    /// gestito. Devo vederlo": it went through the tools' placing, made for a handle along Y, and was
    /// lost aside), as Minecraft holds it: low on the right, nearly upright, leaning in at the top and
    /// seen three quarters on (its curve and string in sight); drawn, it comes up toward the middle (as
    /// the pose from behind, over 0.2 s), the arrow on it aimed at the middle of the screen, its tail back
    /// from the string as far as the draw, the bow trembling a little when fully drawn. Large, its grip
    /// under the edge of the screen, at rest and drawn: no hands are drawn, and there they would be (the
    /// user's wish the same day: "mostralo più grande in modo che possa essere nascosto il fatto che non
    /// si vedono le mani"; and on the other side: on the left, 0.62 m long, the grip in sight). (The
    /// model's string is rigid: it does not bend back with the arrow.)
    /// </summary>
    private void DrawBowThroughEyes(Shader shader)
    {
        float up = _bowRaised * _bowRaised * (3f - 2f * _bowRaised), pull = _bow.Tension;
        float shake = pull > 0.95f ? 0.004f : 0f;
        var at = Vector3.Lerp(BowInEyes, BowDrawnInEyes, up) + HeldSway
            + new Vector3(MathF.Sin((float)_time * 37f), MathF.Sin((float)_time * 29f + 1f), 0f) * shake;
        float scale = BowInEyesLength / BowModelLength;
        // (The model's length, its Z, upright; its string, -X, toward the eye; then turned to show its
        // curve in the screen's plane, the belly toward the middle, and leaning out at the top.)
        var bow = Matrix4x4.CreateScale(scale) * BowUpright * Matrix4x4.CreateRotationY(float.Lerp(BowInEyesTurn, BowDrawnTurn, up))
            * Matrix4x4.CreateRotationZ(-float.Lerp(BowInEyesLean, BowDrawnLean, up)) * Matrix4x4.CreateRotationX(BowDrawnPitch * up)
            * Matrix4x4.CreateTranslation(at);
        _bowModel.Draw(shader, bow * _viewWorld);
        if (!_bow.Drawing || up < 0.5f) return;
        // The arrow on it, from the middle of the string (where the bow, turned, has it: the tail was put
        // straight back of the grip, on the far side of the bow from the string) toward the middle of
        // the screen, its tail drawn back along it.
        // (On the bow's left, its rest: straight on the string it was hidden behind the lower limb.)
        var nock = Vector3.Transform(new Vector3(-BowStringX, 0f, 0f), bow) - Vector3.UnitX * ArrowAside;
        var way = Vector3.Normalize(new Vector3(0f, 0f, -ArrowAimAhead) - nock);
        var tail = nock - way * (ArrowDrawBack * pull);
        float size = ArrowInEyesLength / (2f * ArrowHalf);
        _arrowModel.Draw(shader, ArrowPlaced(tail + way * ArrowInEyesLength / 2f, way, size) * _viewWorld);
    }

    // Through the eyes (the eye's frame: X right, Y up, looking down -Z; metres): where the bow's grip is
    // at rest and drawn, how long it is seen, how it turns and leans; the arrow on it.
    // As Minecraft's bow through the eyes (24 October 2026, the user's screenshot: "l'angolazione è
    // sbagliata"): seen flat, its curve in the screen's plane (turned BowInEyesTurn, nearly a right
    // angle, from the string toward the eye), the belly toward the middle, string and tips off to the
    // right, the top leaning out to the right (BowInEyesLean) and leaving the right edge a little over
    // the middle, the bottom the lower edge; the grip, the curve's leftmost, 0.7 of the way to the right
    // edge and a little under the middle. Seen three quarters on, 1.2 m long with the grip under the
    // lower edge and the top leaning in, the angle was wrong. Drawn: in toward the middle, leaning more.
    // Then (24 October 2026: "non ha una posizione naturale... troppo piccolo e si nota l'assenza della
    // mano"): seen flat as before, more than twice as long and nearly upright, the grip under the
    // screen's lower edge (some 0.43 m down at 0.62 m from the eye), at rest and drawn: the upper limb
    // rises from the lower right toward the right edge over the middle; drawn, in and leaning. Then
    // ("l'arco deve essere con la corda verso dietro e il legno in avanti"): no longer seen flat, across
    // the body, but upright as an archer holds it, the string toward the eye and the wood ahead, turned
    // a little (BowInEyesTurn) to show its curve, the top leaning in; drawn, leaning in more.
    private static readonly Vector3 BowInEyes = new(0.4f, -0.56f, -0.62f), BowDrawnInEyes = new(0.3f, -0.54f, -0.6f);
    private const float BowInEyesLength = 1.4f, BowModelLength = 1.98f;
    private const float BowInEyesTurn = 0.25f, BowDrawnTurn = 0.15f, BowInEyesLean = -0.12f, BowDrawnLean = -0.3f;
    // (Drawn, it points up 10° about its grip, the top back toward the eye: the user's idea for the arrow
    // that stood out of the middle of the limb, "inclinare l'arco verso l'alto di un 10 gradi".)
    private const float BowDrawnPitch = 0.1745f;
    // (The string joins the tips, BowStringX of the model's units on its -X side of the grip; the arrow's tail starts on it. 0.06 + 0.22 × the draw behind the grip, it hung off the straight string.)
    private const float ArrowAside = 0.05f, ArrowInEyesLength = 1f, ArrowDrawBack = 0.12f, ArrowAimAhead = 4f, BowStringX = 0.366f;
    private static readonly Matrix4x4 BowUpright = new(
        0f, 0f, -1f, 0f,
        -1f, 0f, 0f, 0f,
        0f, 1f, 0f, 0f,
        0f, 0f, 0f, 1f);

    private const float ArrowHalf = 0.63f, ArrowModelWide = 0.163f; // (the arrow model's half length and the breadth of its fins, in its units; its point ahead along +Z)
    // Minecraft's arrow, a block being a metre (22 October 2026: "ho appena guardato in minecraft. La
    // freccia è molto più grande e conficcandosi vibra. Riesci a farla IDENTICA?"): McArrowLength 0.9
    // long (its 16 pixels at 0.05625), fins McArrowWide 0.225 across, its point McArrowAhead 0.225
    // ahead of its place (the model moved 4 pixels back); stuck, its place is McArrowBack 0.05 short of
    // where it struck, so some 0.18 of it is in and three quarters stand out; and it shakes for
    // McArrowShake 7 ticks, turned -sin(3s)·s degrees with s the ticks left. Ours was some 0.73 m long
    // and half as thick, centred on its place (half of it in the ground); then, stuck, 1.6 longer and
    // 2.8 thicker about its point. The model stays KayKit's, not Minecraft's crossed pictures.
    private const float McArrowLength = 0.9f, McArrowWide = 0.225f, McArrowAhead = 0.225f, McArrowBack = 0.05f, McArrowShake = 7f;

    // (thick: how much thicker than long it is drawn, across its shaft.)
    private static Matrix4x4 ArrowPlaced(Vector3 at, Vector3 way, float size, float thick = 1f)
    {
        var up = MathF.Abs(way.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY;
        // (CreateWorld sends the model's -Z along "forward": the point, +Z, goes along the way.)
        return Matrix4x4.CreateScale(size * thick, size * thick, size) * Matrix4x4.CreateWorld(at, -way, up);
    }
}
