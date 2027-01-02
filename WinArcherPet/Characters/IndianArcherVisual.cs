using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WinArcherPet.Characters;

public sealed class IndianArcherVisual : ICharacterVisual
{
    private const double CanvasWidth = 110.0;
    private const double CanvasHeight = 120.0;
    private const double FlipCenterX = 55.0;
    private const double ShoulderX = 56.0;
    private const double ShoulderY = 66.0;
    private const double BowArrowTipLocalX = 26.0;
    private const double BowArrowTipLocalY = 0.0;
    private const double RestingBowAngleRad = 0.35;

    private static readonly Brush OutlineBrush = FreezeBrush("#3B2416");
    private static readonly Brush SkinBrush = FreezeBrush("#C98A5B");
    private static readonly Brush SkinShadowBrush = FreezeBrush("#B37447");
    private static readonly Brush CheekBrush = FreezeBrush("#E08B74", 125);
    private static readonly Brush HairBrush = FreezeBrush("#2B1B14");
    private static readonly Brush TunicBrush = FreezeBrush("#D8A66C");
    private static readonly Brush TunicTrimBrush = FreezeBrush("#C47D3E");
    private static readonly Brush TurquoiseBrush = FreezeBrush("#2A9D8F");
    private static readonly Brush CrimsonBrush = FreezeBrush("#C44536");
    private static readonly Brush CreamBrush = FreezeBrush("#F4ECD8");
    private static readonly Brush LeatherBrush = FreezeBrush("#6F4226");
    private static readonly Brush BowWoodBrush = FreezeBrush("#8B4D24");
    private static readonly Brush BootBrush = FreezeBrush("#5C351E");
    private static readonly Brush BeadGoldBrush = FreezeBrush("#E9C46A");
    private static readonly Brush WhiteBrush = FreezeBrush("#FFFFFF");
    private static readonly Brush PupilBrush = FreezeBrush("#211612");
    private static readonly Brush StringBrush = FreezeBrush("#EFE5CF");
    private static readonly Brush MetalBrush = FreezeBrush("#9AA5B1");
    private static readonly Brush MetalDarkBrush = FreezeBrush("#68737E");

    private readonly Canvas _root;
    private readonly ScaleTransform _flipTransform;
    private readonly TranslateTransform _upperBodyBobTransform;
    private readonly TranslateTransform _headTiltTranslate;
    private readonly RotateTransform _headTiltRotate;
    private readonly RotateTransform _feather1Rotate;
    private readonly RotateTransform _feather2Rotate;
    private readonly ScaleTransform _shadowScale;
    private readonly RotateTransform _backLegRotate;
    private readonly TranslateTransform _backLegTranslate;
    private readonly RotateTransform _backFootRotate;
    private readonly RotateTransform _frontLegRotate;
    private readonly TranslateTransform _frontLegTranslate;
    private readonly RotateTransform _frontFootRotate;
    private readonly TranslateTransform _frontFootTranslate;

    private readonly Ellipse _leftEyeOpen;
    private readonly Ellipse _rightEyeOpen;
    private readonly Ellipse _leftPupil;
    private readonly Ellipse _rightPupil;
    private readonly Ellipse _leftEyeGlint;
    private readonly Ellipse _rightEyeGlint;
    private readonly Path _leftEyeBlink;
    private readonly Path _rightEyeBlink;
    private readonly Path _leftBrow;
    private readonly Path _rightBrow;
    private readonly Path _mouthSmile;
    private readonly Ellipse _mouthYawn;
    private readonly Path _mouthFocus;

    private readonly RotateTransform _bowArmRotate;
    private readonly Polyline _bowString;
    private readonly Canvas _nockedArrow;
    private readonly TranslateTransform _nockedArrowTranslate;
    private readonly Ellipse _drawHand;
    private readonly TranslateTransform _drawHandTranslate;

    private readonly RotateTransform _quiverRotate;
    private readonly Polygon _quiverFeather2;
    private readonly Canvas _reloadLayer;
    private readonly Line _reloadArmOutline;
    private readonly Line _reloadArmSkin;
    private readonly Canvas _reloadArrow;
    private readonly RotateTransform _reloadArrowRotate;
    private readonly Ellipse _reloadHand;

    private bool _currentFacingLeft;
    private double _currentBowLocalAngleRad = RestingBowAngleRad;
    private double _currentBodyBobY;

    public string Id => "indian_archer";
    public string DisplayName => "Little Archer";
    public double LogicalWidth => CanvasWidth;
    public double LogicalHeight => CanvasHeight;
    public FrameworkElement RootVisual => _root;

    public IndianArcherVisual()
    {
        _root = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            Background = Brushes.Transparent,
            IsHitTestVisible = true
        };

        // Soft ground shadow (stays centered and unflipped).
        _shadowScale = new ScaleTransform(1.0, 1.0, 27.0, 5.5);
        var shadow = new Ellipse
        {
            Width = 54,
            Height = 11,
            Fill = FreezeBrush("#000000", 60),
            RenderTransform = _shadowScale
        };
        Canvas.SetLeft(shadow, 28);
        Canvas.SetTop(shadow, 105);
        _root.Children.Add(shadow);

        // Main character container flipped horizontally when facing left.
        _flipTransform = new ScaleTransform(1.0, 1.0, FlipCenterX, 0);
        var characterCanvas = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            RenderTransform = _flipTransform
        };
        _root.Children.Add(characterCanvas);

        // 1. Back Quiver (behind body)
        var (quiverGroup, quiverRotate, quiverFeather2) = BuildQuiver();
        _quiverRotate = quiverRotate;
        _quiverFeather2 = quiverFeather2;
        _upperBodyBobTransform = new TranslateTransform(0, 0);
        var torsoAndHead = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            RenderTransform = _upperBodyBobTransform
        };
        torsoAndHead.Children.Add(quiverGroup);

        // 2. Legs & moccasins (stationary anchor at rest, hip-pivoted for walking, front foot can tap)
        _backLegRotate = new RotateTransform(0, 47, 87);
        _backLegTranslate = new TranslateTransform(0, 0);
        var backLegGroup = new TransformGroup();
        backLegGroup.Children.Add(_backLegRotate);
        backLegGroup.Children.Add(_backLegTranslate);
        var backLegCanvas = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            RenderTransform = backLegGroup
        };

        var backLeg = new Rectangle
        {
            Width = 10,
            Height = 18,
            RadiusX = 3,
            RadiusY = 3,
            Fill = SkinShadowBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.8
        };
        Canvas.SetLeft(backLeg, 42);
        Canvas.SetTop(backLeg, 86);
        backLegCanvas.Children.Add(backLeg);

        _backFootRotate = new RotateTransform(0, 41, 107);
        var backBoot = BuildMoccasin(39, 100);
        backBoot.RenderTransform = _backFootRotate;
        backLegCanvas.Children.Add(backBoot);
        characterCanvas.Children.Add(backLegCanvas);

        _frontLegRotate = new RotateTransform(0, 63, 87);
        _frontLegTranslate = new TranslateTransform(0, 0);
        var frontLegGroup = new TransformGroup();
        frontLegGroup.Children.Add(_frontLegRotate);
        frontLegGroup.Children.Add(_frontLegTranslate);
        var frontLegCanvas = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            RenderTransform = frontLegGroup
        };

        var frontLeg = new Rectangle
        {
            Width = 10,
            Height = 18,
            RadiusX = 3,
            RadiusY = 3,
            Fill = SkinBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.8
        };
        Canvas.SetLeft(frontLeg, 58);
        Canvas.SetTop(frontLeg, 86);
        frontLegCanvas.Children.Add(frontLeg);

        _frontFootRotate = new RotateTransform(0, 58, 107);
        _frontFootTranslate = new TranslateTransform(0, 0);
        var frontFootGroup = new TransformGroup();
        frontFootGroup.Children.Add(_frontFootRotate);
        frontFootGroup.Children.Add(_frontFootTranslate);
        var frontBoot = BuildMoccasin(56, 100);
        frontBoot.RenderTransform = frontFootGroup;
        frontLegCanvas.Children.Add(frontBoot);
        characterCanvas.Children.Add(frontLegCanvas);

        // 3. Torso (buckskin tunic + fringe + turquoise/crimson sash)
        BuildTorso(torsoAndHead);

        // 4. Head group (subtle tilt when looking around or yawning)
        _headTiltRotate = new RotateTransform(0, 55, 52);
        _headTiltTranslate = new TranslateTransform(0, 0);
        var headGroupTransforms = new TransformGroup();
        headGroupTransforms.Children.Add(_headTiltRotate);
        headGroupTransforms.Children.Add(_headTiltTranslate);

        var headCanvas = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            RenderTransform = headGroupTransforms
        };

        // Feathers (behind headband edge)
        var (feather1, feather2) = BuildFeathers();
        _feather1Rotate = (RotateTransform)feather1.RenderTransform;
        _feather2Rotate = (RotateTransform)feather2.RenderTransform;
        headCanvas.Children.Add(feather1);
        headCanvas.Children.Add(feather2);

        // Back hair & braids
        BuildHairBack(headCanvas);

        // Round cute head
        var head = new Ellipse
        {
            Width = 42,
            Height = 40,
            Fill = SkinBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 2.0
        };
        Canvas.SetLeft(head, 34);
        Canvas.SetTop(head, 18);
        headCanvas.Children.Add(head);

        // Ear
        var ear = new Ellipse
        {
            Width = 9,
            Height = 11,
            Fill = SkinShadowBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.6
        };
        Canvas.SetLeft(ear, 31);
        Canvas.SetTop(ear, 35);
        headCanvas.Children.Add(ear);

        // Forehead bangs & headband
        BuildHairFrontAndHeadband(headCanvas);

        // Rosy cheeks
        var leftCheek = new Ellipse { Width = 7, Height = 4.5, Fill = CheekBrush };
        Canvas.SetLeft(leftCheek, 46);
        Canvas.SetTop(leftCheek, 44);
        headCanvas.Children.Add(leftCheek);

        var rightCheek = new Ellipse { Width = 7, Height = 4.5, Fill = CheekBrush };
        Canvas.SetLeft(rightCheek, 63);
        Canvas.SetTop(rightCheek, 44);
        headCanvas.Children.Add(rightCheek);

        // Eyes (open + blinking paths)
        _leftEyeOpen = new Ellipse
        {
            Width = 8.5,
            Height = 9.5,
            Fill = WhiteBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.3
        };
        Canvas.SetLeft(_leftEyeOpen, 47);
        Canvas.SetTop(_leftEyeOpen, 35);
        headCanvas.Children.Add(_leftEyeOpen);

        _rightEyeOpen = new Ellipse
        {
            Width = 8.5,
            Height = 9.5,
            Fill = WhiteBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.3
        };
        Canvas.SetLeft(_rightEyeOpen, 60.5);
        Canvas.SetTop(_rightEyeOpen, 35);
        headCanvas.Children.Add(_rightEyeOpen);

        _leftPupil = new Ellipse { Width = 4.6, Height = 5.2, Fill = PupilBrush };
        Canvas.SetLeft(_leftPupil, 50);
        Canvas.SetTop(_leftPupil, 37.2);
        headCanvas.Children.Add(_leftPupil);

        _rightPupil = new Ellipse { Width = 4.6, Height = 5.2, Fill = PupilBrush };
        Canvas.SetLeft(_rightPupil, 63.5);
        Canvas.SetTop(_rightPupil, 37.2);
        headCanvas.Children.Add(_rightPupil);

        _leftEyeGlint = new Ellipse { Width = 1.8, Height = 1.8, Fill = WhiteBrush };
        Canvas.SetLeft(_leftEyeGlint, 52);
        Canvas.SetTop(_leftEyeGlint, 37.8);
        headCanvas.Children.Add(_leftEyeGlint);

        _rightEyeGlint = new Ellipse { Width = 1.8, Height = 1.8, Fill = WhiteBrush };
        Canvas.SetLeft(_rightEyeGlint, 65.5);
        Canvas.SetTop(_rightEyeGlint, 37.8);
        headCanvas.Children.Add(_rightEyeGlint);

        _leftEyeBlink = new Path
        {
            Data = Geometry.Parse("M 47.5,40 Q 51.2,43 55,40"),
            Stroke = OutlineBrush,
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Visibility = Visibility.Collapsed
        };
        headCanvas.Children.Add(_leftEyeBlink);

        _rightEyeBlink = new Path
        {
            Data = Geometry.Parse("M 61,40 Q 64.7,43 68.5,40"),
            Stroke = OutlineBrush,
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Visibility = Visibility.Collapsed
        };
        headCanvas.Children.Add(_rightEyeBlink);

        // Eyebrows
        _leftBrow = new Path
        {
            Data = Geometry.Parse("M 47.5,33.5 Q 51.2,31.5 55,33.2"),
            Stroke = HairBrush,
            StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        headCanvas.Children.Add(_leftBrow);

        _rightBrow = new Path
        {
            Data = Geometry.Parse("M 60.5,33.2 Q 64.2,31.5 68.2,33.5"),
            Stroke = HairBrush,
            StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        headCanvas.Children.Add(_rightBrow);

        // Tiny nose dot
        var nose = new Path
        {
            Data = Geometry.Parse("M 57.5,42 Q 59,43.5 57.2,44.5"),
            Stroke = SkinShadowBrush,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        headCanvas.Children.Add(nose);

        // Mouth variations
        _mouthSmile = new Path
        {
            Data = Geometry.Parse("M 53,48.5 Q 57.5,52 62,48.2"),
            Stroke = OutlineBrush,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        headCanvas.Children.Add(_mouthSmile);

        _mouthFocus = new Path
        {
            Data = Geometry.Parse("M 54,49.5 L 61,48.8"),
            Stroke = OutlineBrush,
            StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Visibility = Visibility.Collapsed
        };
        headCanvas.Children.Add(_mouthFocus);

        _mouthYawn = new Ellipse
        {
            Width = 7,
            Height = 8,
            Fill = FreezeBrush("#7B2D26"),
            Stroke = OutlineBrush,
            StrokeThickness = 1.5,
            Visibility = Visibility.Collapsed
        };
        Canvas.SetLeft(_mouthYawn, 54);
        Canvas.SetTop(_mouthYawn, 46.5);
        headCanvas.Children.Add(_mouthYawn);

        torsoAndHead.Children.Add(headCanvas);

        // 5. Articulated Bow Arm pivoting at shoulder (56, 66)
        _bowArmRotate = new RotateTransform(RestingBowAngleRad * 180.0 / Math.PI);
        var bowArmCanvas = new Canvas
        {
            Width = 1,
            Height = 1,
            RenderTransform = _bowArmRotate
        };
        Canvas.SetLeft(bowArmCanvas, ShoulderX);
        Canvas.SetTop(bowArmCanvas, ShoulderY);

        // Extended front arm
        var armSleeve = new Rectangle
        {
            Width = 12,
            Height = 8.5,
            RadiusX = 4,
            RadiusY = 4,
            Fill = TunicBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.6
        };
        Canvas.SetLeft(armSleeve, -3);
        Canvas.SetTop(armSleeve, -4.2);
        bowArmCanvas.Children.Add(armSleeve);

        var forearm = new Rectangle
        {
            Width = 16,
            Height = 6.5,
            RadiusX = 3,
            RadiusY = 3,
            Fill = SkinBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.6
        };
        Canvas.SetLeft(forearm, 5);
        Canvas.SetTop(forearm, -3.2);
        bowArmCanvas.Children.Add(forearm);

        // Bowstring (behind grip hand & bow wood)
        _bowString = new Polyline
        {
            Stroke = StringBrush,
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round,
            Points = new PointCollection
            {
                new(14, -22),
                new(14, 0),
                new(14, 22)
            }
        };
        bowArmCanvas.Children.Add(_bowString);

        // Wooden recurve bow
        var bowWood = new Path
        {
            Data = Geometry.Parse("M 14,-22 C 25,-16 25,16 14,22"),
            Stroke = BowWoodBrush,
            StrokeThickness = 4.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        bowArmCanvas.Children.Add(bowWood);

        var bowOutline = new Path
        {
            Data = Geometry.Parse("M 14,-22 C 25,-16 25,16 14,22"),
            Stroke = OutlineBrush,
            StrokeThickness = 1.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        // Slight highlight on the outer bow curve gives nice cartoon depth.
        bowOutline.Opacity = 0.45;
        bowArmCanvas.Children.Add(bowOutline);

        // Bow grip wrapping
        var gripWrap = new Rectangle
        {
            Width = 5.5,
            Height = 7,
            RadiusX = 1.5,
            RadiusY = 1.5,
            Fill = TurquoiseBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.1
        };
        Canvas.SetLeft(gripWrap, 19);
        Canvas.SetTop(gripWrap, -3.5);
        bowArmCanvas.Children.Add(gripWrap);

        // Nocked arrow on the bow
        _nockedArrowTranslate = new TranslateTransform(0, 0);
        _nockedArrow = BuildArrowGraphic().Root;
        _nockedArrow.RenderTransform = _nockedArrowTranslate;
        Canvas.SetLeft(_nockedArrow, BowArrowTipLocalX);
        Canvas.SetTop(_nockedArrow, BowArrowTipLocalY);
        bowArmCanvas.Children.Add(_nockedArrow);

        // Front hand gripping bow
        var gripHand = new Ellipse
        {
            Width = 7.5,
            Height = 7.5,
            Fill = SkinBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(gripHand, 17.5);
        Canvas.SetTop(gripHand, -3.8);
        bowArmCanvas.Children.Add(gripHand);

        // Back drawing hand pulling the bowstring
        _drawHandTranslate = new TranslateTransform(0, 0);
        _drawHand = new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = SkinShadowBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.5,
            RenderTransform = _drawHandTranslate
        };
        Canvas.SetLeft(_drawHand, 10.5);
        Canvas.SetTop(_drawHand, -3.5);
        bowArmCanvas.Children.Add(_drawHand);

        torsoAndHead.Children.Add(bowArmCanvas);

        // 6. Quiver reload arm, pulled arrow, and hand (above torso/head, hidden unless Reloading)
        _reloadLayer = new Canvas
        {
            Width = CanvasWidth,
            Height = CanvasHeight,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };

        _reloadArmOutline = new Line
        {
            X1 = 43,
            Y1 = 63,
            X2 = 43,
            Y2 = 63,
            Stroke = OutlineBrush,
            StrokeThickness = 8.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        _reloadLayer.Children.Add(_reloadArmOutline);

        _reloadArmSkin = new Line
        {
            X1 = 43,
            Y1 = 63,
            X2 = 43,
            Y2 = 63,
            Stroke = SkinShadowBrush,
            StrokeThickness = 5.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        _reloadLayer.Children.Add(_reloadArmSkin);

        _reloadArrowRotate = new RotateTransform(-115);
        _reloadArrow = BuildArrowGraphic().Root;
        _reloadArrow.RenderTransform = _reloadArrowRotate;
        _reloadArrow.Visibility = Visibility.Collapsed;
        _reloadLayer.Children.Add(_reloadArrow);

        _reloadHand = new Ellipse
        {
            Width = 7.0,
            Height = 7.0,
            Fill = SkinShadowBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.5
        };
        _reloadLayer.Children.Add(_reloadHand);

        torsoAndHead.Children.Add(_reloadLayer);
        characterCanvas.Children.Add(torsoAndHead);
    }

    public Point GetProjectileSpawnLocal()
    {
        double cos = Math.Cos(_currentBowLocalAngleRad);
        double sin = Math.Sin(_currentBowLocalAngleRad);

        double x = ShoulderX + BowArrowTipLocalX * cos - BowArrowTipLocalY * sin;
        double y = ShoulderY + _currentBodyBobY + BowArrowTipLocalX * sin + BowArrowTipLocalY * cos;

        if (_currentFacingLeft)
        {
            x = 2.0 * FlipCenterX - x;
        }

        return new Point(x, y);
    }

    public void Update(CharacterRenderState state)
    {
        _currentFacingLeft = state.FacingLeft;
        _flipTransform.ScaleX = state.FacingLeft ? -1.0 : 1.0;

        bool isCombatActive = state.Activity is CharacterActivity.Aiming
            or CharacterActivity.Drawing
            or CharacterActivity.Recoil
            or CharacterActivity.Reloading;
        bool isReloading = state.Activity == CharacterActivity.Reloading;
        double reloadP = Math.Clamp(state.ReloadProgress, 0.0, 1.0);
        double walkAmt = Math.Clamp(state.WalkAmount, 0.0, 1.0);
        if (walkAmt < 0.0005)
        {
            walkAmt = 0.0;
        }

        // Procedural hip-pivoted walk cycle (all transforms exactly zero/1.0 when walkAmt == 0)
        double walkSin = 0.0;
        double walkCos = 0.0;
        if (walkAmt > 0.0)
        {
            double p = state.WalkPhase;
            walkSin = Math.Sin(p);
            walkCos = Math.Cos(p);
            double frontLift = Math.Max(0.0, walkCos);
            double backLift = Math.Max(0.0, -walkCos);

            _frontLegRotate.Angle = -18.0 * walkSin * walkAmt;
            _backLegRotate.Angle = 18.0 * walkSin * walkAmt;
            _frontLegTranslate.X = -3.8 * walkAmt;
            _frontLegTranslate.Y = -2.5 * frontLift * walkAmt;
            _backLegTranslate.X = 3.8 * walkAmt;
            _backLegTranslate.Y = -2.5 * backLift * walkAmt;
            _backFootRotate.Angle = -8.0 * backLift * walkAmt;
            _shadowScale.ScaleX = 1.0 + 0.07 * Math.Abs(walkSin) * walkAmt;
        }
        else
        {
            _frontLegRotate.Angle = 0.0;
            _backLegRotate.Angle = 0.0;
            _frontLegTranslate.X = 0.0;
            _frontLegTranslate.Y = 0.0;
            _backLegTranslate.X = 0.0;
            _backLegTranslate.Y = 0.0;
            _backFootRotate.Angle = 0.0;
            _shadowScale.ScaleX = 1.0;
        }

        // Breathing & subtle idle bob
        double breatheSpeed = isCombatActive ? 3.2 : 2.1;
        double breatheAmp = isCombatActive ? 1.0 : 1.4;
        double bobY = Math.Sin(state.TotalTime * breatheSpeed) * breatheAmp;

        if (walkAmt > 0.0)
        {
            bobY -= Math.Abs(walkCos) * 1.7 * walkAmt;
        }

        if (state.Activity == CharacterActivity.BoredYawn)
        {
            double yawnPulse = Math.Sin(Math.Clamp(state.ActivityTime / 1.8, 0.0, 1.0) * Math.PI);
            bobY -= yawnPulse * 2.2;
        }

        _currentBodyBobY = bobY;
        _upperBodyBobTransform.Y = bobY;

        // Feather sway + recoil bounce
        double recoilBounce = state.RecoilProgress > 0.0
            ? Math.Sin(state.RecoilProgress * Math.PI * 3.0) * Math.Exp(-state.RecoilProgress * 3.0) * 14.0
            : 0.0;
        double walkFeatherSway = walkAmt > 0.0 ? Math.Sin(state.WalkPhase * 2.0) * 2.4 * walkAmt : 0.0;
        _feather1Rotate.Angle = Math.Sin(state.TotalTime * 2.6) * 4.5 + recoilBounce + walkFeatherSway;
        _feather2Rotate.Angle = Math.Cos(state.TotalTime * 2.2 + 0.6) * 5.2 + recoilBounce * 1.15 + walkFeatherSway;

        // Flip-safe bow aim angle
        double targetBowRad;
        if (isReloading)
        {
            // Gently lower the bow while grabbing a fresh arrow from the quiver.
            double desiredAim = state.FacingLeft
                ? Math.Atan2(Math.Sin(state.WorldAimAngleRad), -Math.Cos(state.WorldAimAngleRad))
                : state.WorldAimAngleRad;
            double clampedAim = Math.Clamp(desiredAim, -1.35, 1.35);
            double easeInOut = SmoothStep(Math.Clamp((reloadP - 0.55) / 0.45, 0.0, 1.0));
            targetBowRad = Lerp(0.20, clampedAim, easeInOut);
        }
        else if (isCombatActive)
        {
            if (state.FacingLeft)
            {
                double mirrored = Math.Atan2(Math.Sin(state.WorldAimAngleRad), -Math.Cos(state.WorldAimAngleRad));
                targetBowRad = Math.Clamp(mirrored, -1.35, 1.35);
            }
            else
            {
                targetBowRad = Math.Clamp(state.WorldAimAngleRad, -1.35, 1.35);
            }
        }
        else
        {
            // Relaxed resting angle with subtle idle sway (and gentle counter-swing while walking)
            targetBowRad = RestingBowAngleRad + Math.Sin(state.TotalTime * 1.4) * 0.04
                - 0.08 * walkAmt + walkSin * 0.07 * walkAmt;
        }

        double lerpRate = isCombatActive ? 0.50 : 0.18;
        _currentBowLocalAngleRad += (targetBowRad - _currentBowLocalAngleRad) * lerpRate;
        _bowArmRotate.Angle = _currentBowLocalAngleRad * 180.0 / Math.PI;

        // Bowstring pull and post-shot vibration
        double pullX = 0.0;
        if (state.DrawProgress > 0.0)
        {
            pullX = -15.0 * Math.Clamp(state.DrawProgress, 0.0, 1.0);
        }
        else if (state.RecoilProgress > 0.0)
        {
            double t = state.RecoilProgress;
            pullX = Math.Sin(t * Math.PI * 6.0) * Math.Exp(-t * 4.2) * 5.5;
        }

        double stringMidX = 14.0 + pullX;
        _bowString.Points[1] = new Point(stringMidX, 0);

        // Nocked arrow is visible only while aiming or drawing (hidden during recoil and reload).
        bool showNockedArrow = state.Activity is CharacterActivity.Aiming or CharacterActivity.Drawing;
        _nockedArrow.Visibility = showNockedArrow ? Visibility.Visible : Visibility.Collapsed;
        _nockedArrowTranslate.X = pullX;

        // Draw hand moves back along with bowstring; hidden during quiver reload while _reloadHand is active.
        _drawHandTranslate.X = pullX;
        _drawHand.Visibility = isCombatActive && !isReloading ? Visibility.Visible : Visibility.Collapsed;

        // 3-phase quiver reload choreography
        if (isReloading)
        {
            _reloadLayer.Visibility = Visibility.Visible;

            double nockHandX = ShoulderX + 14.0 * Math.Cos(_currentBowLocalAngleRad);
            double nockHandY = ShoulderY + 14.0 * Math.Sin(_currentBowLocalAngleRad);
            double nockArrowDeg = _currentBowLocalAngleRad * 180.0 / Math.PI;

            double handX;
            double handY;

            if (reloadP < 0.28)
            {
                // Phase 1: Reach back from chest/bow to the brown quiver pouch mouth (18, 61).
                double t = SmoothStep(reloadP / 0.28);
                handX = Lerp(64.0, 18.0, t);
                handY = Lerp(66.0, 61.0, t);
                _reloadArrow.Visibility = Visibility.Collapsed;
                _quiverRotate.Angle = 0.0;
                _quiverFeather2.Visibility = Visibility.Visible;
            }
            else if (reloadP < 0.60)
            {
                // Phase 2: Pull fresh arrow fletching-first straight out along the brown pouch axis (+68 deg -> +58 deg).
                double t = SmoothStep((reloadP - 0.28) / 0.32);
                handX = Lerp(18.0, 11.0, t);
                handY = Lerp(61.0, 43.0, t);

                double arrowDeg = Lerp(68.0, 58.0, t);
                double arrowRad = arrowDeg * Math.PI / 180.0;
                double tipOffset = 28.0;

                _reloadArrowRotate.Angle = arrowDeg;
                Canvas.SetLeft(_reloadArrow, handX + Math.Cos(arrowRad) * tipOffset);
                Canvas.SetTop(_reloadArrow, handY + Math.Sin(arrowRad) * tipOffset);
                _reloadArrow.Visibility = Visibility.Visible;

                // Subtle tug on the quiver pouch while drawing the arrow out.
                _quiverRotate.Angle = Math.Sin(t * Math.PI * 2.0) * 4.5;
                _quiverFeather2.Visibility = Visibility.Visible;
            }
            else
            {
                // Phase 3: Swing arrow smoothly across his chest/waist directly onto the bowstring nock.
                double t = SmoothStep((reloadP - 0.60) / 0.40);
                // Quadratic Bezier arc through (42, 62) so it never crosses behind his head.
                handX = QuadBezier(11.0, 42.0, nockHandX, t);
                handY = QuadBezier(43.0, 62.0, nockHandY, t);

                double arrowDeg = Lerp(58.0, nockArrowDeg, t);
                double arrowRad = arrowDeg * Math.PI / 180.0;
                double tipOffset = Lerp(28.0, 12.0, t);

                _reloadArrowRotate.Angle = arrowDeg;
                Canvas.SetLeft(_reloadArrow, handX + Math.Cos(arrowRad) * tipOffset);
                Canvas.SetTop(_reloadArrow, handY + Math.Sin(arrowRad) * tipOffset);
                _reloadArrow.Visibility = Visibility.Visible;

                _quiverRotate.Angle = 0.0;
                _quiverFeather2.Visibility = Visibility.Visible;
            }

            _reloadArmOutline.X2 = handX;
            _reloadArmOutline.Y2 = handY;
            _reloadArmSkin.X2 = handX;
            _reloadArmSkin.Y2 = handY;
            Canvas.SetLeft(_reloadHand, handX - 3.5);
            Canvas.SetTop(_reloadHand, handY - 3.5);
        }
        else
        {
            _reloadLayer.Visibility = Visibility.Collapsed;
            _reloadArrow.Visibility = Visibility.Collapsed;
            _quiverRotate.Angle = walkAmt > 0.0 ? Math.Sin(state.WalkPhase * 2.0) * 2.2 * walkAmt : 0.0;
            _quiverFeather2.Visibility = Visibility.Visible;
        }

        // Foot tap during BoredFootTap, or ankle tilt during walk forward swing
        if (state.Activity == CharacterActivity.BoredFootTap)
        {
            double tap = Math.Abs(Math.Sin(state.ActivityTime * 7.5));
            _frontFootRotate.Angle = -14.0 * tap;
            _frontFootTranslate.Y = -2.2 * tap;
        }
        else if (walkAmt > 0.0)
        {
            _frontFootRotate.Angle = -8.0 * Math.Max(0.0, walkCos) * walkAmt;
            _frontFootTranslate.Y = 0.0;
        }
        else
        {
            _frontFootRotate.Angle = 0.0;
            _frontFootTranslate.Y = 0.0;
        }

        // Head tilt & eye gaze
        double headTilt = 0.0;
        double pupilOffsetX = 0.0;
        double pupilOffsetY = 0.0;

        switch (state.Activity)
        {
            case CharacterActivity.BoredLookLeft:
                headTilt = -7.0;
                pupilOffsetX = state.FacingLeft ? 1.8 : -2.2;
                pupilOffsetY = -0.3;
                break;
            case CharacterActivity.BoredLookRight:
                headTilt = 7.0;
                pupilOffsetX = state.FacingLeft ? -2.2 : 1.8;
                pupilOffsetY = -0.3;
                break;
            case CharacterActivity.BoredYawn:
                headTilt = -6.0 * Math.Sin(Math.Clamp(state.ActivityTime / 1.8, 0.0, 1.0) * Math.PI);
                break;
            case CharacterActivity.BoredWalk:
                headTilt = 2.0 * walkAmt;
                pupilOffsetX = 1.5;
                pupilOffsetY = 0.0;
                break;
            case CharacterActivity.Reloading:
                double lookBackFactor = reloadP < 0.60
                    ? SmoothStep(Math.Min(1.0, reloadP / 0.25))
                    : 1.0 - SmoothStep((reloadP - 0.60) / 0.40);
                headTilt = -5.0 * lookBackFactor;
                pupilOffsetX = Lerp(Math.Cos(_currentBowLocalAngleRad) * 1.9, -2.2, lookBackFactor);
                pupilOffsetY = Lerp(Math.Sin(_currentBowLocalAngleRad) * 1.6, 1.2, lookBackFactor);
                break;
            case CharacterActivity.Aiming:
            case CharacterActivity.Drawing:
            case CharacterActivity.Recoil:
                pupilOffsetX = Math.Cos(_currentBowLocalAngleRad) * 1.9;
                pupilOffsetY = Math.Sin(_currentBowLocalAngleRad) * 1.6;
                headTilt = Math.Clamp(_currentBowLocalAngleRad * 6.0, -5.0, 5.0);
                break;
            default:
                pupilOffsetX = 0.8;
                pupilOffsetY = 0.0;
                break;
        }

        _headTiltRotate.Angle = headTilt;
        _headTiltTranslate.Y = state.Activity == CharacterActivity.BoredYawn ? -1.0 : 0.0;

        // Blinking (also close eyes briefly mid-yawn)
        bool yawnEyesClosed = state.Activity == CharacterActivity.BoredYawn
            && state.ActivityTime > 0.35 && state.ActivityTime < 1.35;
        bool eyesClosed = state.IsBlinking || yawnEyesClosed;

        var openVis = eyesClosed ? Visibility.Collapsed : Visibility.Visible;
        var blinkVis = eyesClosed ? Visibility.Visible : Visibility.Collapsed;

        _leftEyeOpen.Visibility = openVis;
        _rightEyeOpen.Visibility = openVis;
        _leftPupil.Visibility = openVis;
        _rightPupil.Visibility = openVis;
        _leftEyeGlint.Visibility = openVis;
        _rightEyeGlint.Visibility = openVis;
        _leftEyeBlink.Visibility = blinkVis;
        _rightEyeBlink.Visibility = blinkVis;

        Canvas.SetLeft(_leftPupil, 49.0 + pupilOffsetX);
        Canvas.SetTop(_leftPupil, 37.2 + pupilOffsetY);
        Canvas.SetLeft(_rightPupil, 62.5 + pupilOffsetX);
        Canvas.SetTop(_rightPupil, 37.2 + pupilOffsetY);
        Canvas.SetLeft(_leftEyeGlint, 51.0 + pupilOffsetX);
        Canvas.SetTop(_leftEyeGlint, 37.8 + pupilOffsetY);
        Canvas.SetLeft(_rightEyeGlint, 64.5 + pupilOffsetX);
        Canvas.SetTop(_rightEyeGlint, 37.8 + pupilOffsetY);

        // Focused eyebrows while drawing
        if (state.Activity == CharacterActivity.Drawing || state.DrawProgress > 0.15)
        {
            _leftBrow.Data = Geometry.Parse("M 47.5,32.5 L 55,34.4");
            _rightBrow.Data = Geometry.Parse("M 60.5,34.4 L 68.2,32.5");
        }
        else if (state.Activity == CharacterActivity.BoredYawn)
        {
            _leftBrow.Data = Geometry.Parse("M 47.5,31.8 Q 51.2,29.5 55,31.8");
            _rightBrow.Data = Geometry.Parse("M 60.5,31.8 Q 64.2,29.5 68.2,31.8");
        }
        else
        {
            _leftBrow.Data = Geometry.Parse("M 47.5,33.5 Q 51.2,31.5 55,33.2");
            _rightBrow.Data = Geometry.Parse("M 60.5,33.2 Q 64.2,31.5 68.2,33.5");
        }

        // Mouth state
        _mouthYawn.Visibility = state.Activity == CharacterActivity.BoredYawn ? Visibility.Visible : Visibility.Collapsed;
        _mouthFocus.Visibility = state.Activity is CharacterActivity.Drawing or CharacterActivity.Aiming
            ? Visibility.Visible
            : Visibility.Collapsed;
        _mouthSmile.Visibility = (_mouthYawn.Visibility == Visibility.Collapsed && _mouthFocus.Visibility == Visibility.Collapsed)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public IProjectileVisual CreateProjectileVisual() => BuildArrowGraphic();

    private sealed class ArrowProjectileVisual : IProjectileVisual
    {
        private readonly Line _shaft;
        private readonly Line _shaftInner;
        private readonly Polygon _tip;
        private readonly Polygon _tipShade;

        public Canvas Root { get; }
        public FrameworkElement RootVisual => Root;

        public ArrowProjectileVisual(Canvas root, Line shaft, Line shaftInner, Polygon tip, Polygon tipShade)
        {
            Root = root;
            _shaft = shaft;
            _shaftInner = shaftInner;
            _tip = tip;
            _tipShade = tipShade;
        }

        public void SetEmbedded(bool embedded)
        {
            if (embedded)
            {
                _tip.Visibility = Visibility.Collapsed;
                _tipShade.Visibility = Visibility.Collapsed;
                _shaft.X2 = 0.0;
                _shaftInner.X2 = 0.0;
            }
            else
            {
                _tip.Visibility = Visibility.Visible;
                _tipShade.Visibility = Visibility.Visible;
                _shaft.X2 = -5.0;
                _shaftInner.X2 = -5.0;
            }
        }
    }

    private static ArrowProjectileVisual BuildArrowGraphic()
    {
        // Tip is strictly at (0, 0), pointing along +X.
        var arrow = new Canvas
        {
            Width = 0,
            Height = 0,
            IsHitTestVisible = false
        };

        // Wooden shaft (-32..0)
        var shaft = new Line
        {
            X1 = -32,
            Y1 = 0,
            X2 = -5,
            Y2 = 0,
            Stroke = OutlineBrush,
            StrokeThickness = 3.2,
            StrokeStartLineCap = PenLineCap.Round
        };
        arrow.Children.Add(shaft);

        var shaftInner = new Line
        {
            X1 = -31.5,
            Y1 = 0,
            X2 = -5,
            Y2 = 0,
            Stroke = FreezeBrush("#C48A4D"),
            StrokeThickness = 1.7,
            StrokeStartLineCap = PenLineCap.Round
        };
        arrow.Children.Add(shaftInner);

        // Red & cream fletching (-34..-25)
        var topFletch = new Polygon
        {
            Points = new PointCollection
            {
                new(-25, -0.5),
                new(-31, -4.5),
                new(-34.5, -4.0),
                new(-30.5, -0.5)
            },
            Fill = CrimsonBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 0.8,
            StrokeLineJoin = PenLineJoin.Round
        };
        arrow.Children.Add(topFletch);

        var bottomFletch = new Polygon
        {
            Points = new PointCollection
            {
                new(-25, 0.5),
                new(-31, 4.5),
                new(-34.5, 4.0),
                new(-30.5, 0.5)
            },
            Fill = CreamBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 0.8,
            StrokeLineJoin = PenLineJoin.Round
        };
        arrow.Children.Add(bottomFletch);

        // Metallic arrowhead (-8..0) with tip at exact (0, 0)
        var tip = new Polygon
        {
            Points = new PointCollection
            {
                new(0, 0),
                new(-8.5, -3.7),
                new(-6.2, 0),
                new(-8.5, 3.7)
            },
            Fill = MetalBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.0,
            StrokeLineJoin = PenLineJoin.Round
        };
        arrow.Children.Add(tip);

        var tipShade = new Polygon
        {
            Points = new PointCollection
            {
                new(0, 0),
                new(-6.2, 0),
                new(-8.5, 3.7)
            },
            Fill = MetalDarkBrush
        };
        arrow.Children.Add(tipShade);

        return new ArrowProjectileVisual(arrow, shaft, shaftInner, tip, tipShade);
    }

    private static (Canvas Quiver, RotateTransform Rotate, Polygon Feather2) BuildQuiver()
    {
        var quiverRotate = new RotateTransform(0, 24, 76);
        var quiver = new Canvas
        {
            RenderTransform = quiverRotate
        };

        // Peeking arrow feathers
        var f1 = new Polygon
        {
            Points = new PointCollection { new(32, 47), new(26, 37), new(31, 35), new(35, 45) },
            Fill = CrimsonBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.1
        };
        quiver.Children.Add(f1);

        var f2 = new Polygon
        {
            Points = new PointCollection { new(36, 46), new(33, 35), new(38, 34), new(40, 45) },
            Fill = CreamBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.1
        };
        quiver.Children.Add(f2);

        var f3 = new Polygon
        {
            Points = new PointCollection { new(40, 47), new(40, 36), new(44, 37), new(43, 47) },
            Fill = TurquoiseBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.1
        };
        quiver.Children.Add(f3);

        // Leather pouch tilted on back
        var bag = new Rectangle
        {
            Width = 13,
            Height = 32,
            RadiusX = 4,
            RadiusY = 4,
            Fill = LeatherBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.8,
            RenderTransform = new RotateTransform(-22, 38, 62)
        };
        Canvas.SetLeft(bag, 32);
        Canvas.SetTop(bag, 45);
        quiver.Children.Add(bag);

        return (quiver, quiverRotate, f2);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double SmoothStep(double t)
    {
        double c = Math.Clamp(t, 0.0, 1.0);
        return c * c * (3.0 - 2.0 * c);
    }

    private static double QuadBezier(double p0, double p1, double p2, double t)
    {
        double u = 1.0 - t;
        return u * u * p0 + 2.0 * u * t * p1 + t * t * p2;
    }

    private static Canvas BuildMoccasin(double left, double top)
    {
        var boot = new Canvas();
        var shoe = new Path
        {
            Data = Geometry.Parse($"M {left},{top} L {left + 12},{top} L {left + 16},{top + 5} Q {left + 17},{top + 9} {left + 11},{top + 9} L {left},{top + 9} Q {left - 2},{top + 5} {left},{top} Z"),
            Fill = BootBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.7,
            StrokeLineJoin = PenLineJoin.Round
        };
        boot.Children.Add(shoe);

        var trim = new Line
        {
            X1 = left + 1,
            Y1 = top + 2.5,
            X2 = left + 11,
            Y2 = top + 2.5,
            Stroke = TurquoiseBrush,
            StrokeThickness = 1.7
        };
        boot.Children.Add(trim);

        return boot;
    }

    private static void BuildTorso(Canvas target)
    {
        // Buckskin tunic body
        var tunic = new Path
        {
            Data = Geometry.Parse("M 42,57 Q 55,54 68,57 L 72,88 L 38,88 Z"),
            Fill = TunicBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.9,
            StrokeLineJoin = PenLineJoin.Round
        };
        target.Children.Add(tunic);

        // Fringe hem triangles
        var fringe = new Path
        {
            Data = Geometry.Parse("M 38,86 L 42,92 L 46,86 L 50,92 L 54,86 L 58,92 L 62,86 L 66,92 L 70,86 L 72,89"),
            Fill = TunicTrimBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round
        };
        target.Children.Add(fringe);

        // Diagonal turquoise & crimson sash
        var sash = new Polygon
        {
            Points = new PointCollection
            {
                new(43, 57),
                new(49, 57),
                new(69, 80),
                new(64, 83)
            },
            Fill = TurquoiseBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.2
        };
        target.Children.Add(sash);

        // Waist belt
        var belt = new Rectangle
        {
            Width = 31,
            Height = 5.5,
            RadiusX = 2,
            RadiusY = 2,
            Fill = CrimsonBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.4
        };
        Canvas.SetLeft(belt, 39.5);
        Canvas.SetTop(belt, 76);
        target.Children.Add(belt);

        var buckle = new Rectangle
        {
            Width = 6,
            Height = 6,
            RadiusX = 1,
            RadiusY = 1,
            Fill = BeadGoldBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.1
        };
        Canvas.SetLeft(buckle, 52);
        Canvas.SetTop(buckle, 75.8);
        target.Children.Add(buckle);
    }

    private static (Path Feather1, Path Feather2) BuildFeathers()
    {
        var feather1 = new Path
        {
            Data = Geometry.Parse("M 42,27 C 32,18 28,8 31,2 C 38,6 44,16 44,27 Z"),
            Fill = CreamBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = new RotateTransform(0, 42, 26)
        };

        var feather2 = new Path
        {
            Data = Geometry.Parse("M 46,24 C 41,14 42,4 47,1 C 52,5 53,16 48,24 Z"),
            Fill = CrimsonBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = new RotateTransform(0, 46, 24)
        };

        return (feather1, feather2);
    }

    private static void BuildHairBack(Canvas headCanvas)
    {
        // Back hair mass
        var hairBack = new Path
        {
            Data = Geometry.Parse("M 34,34 C 31,20 44,13 62,16 C 72,18 77,26 75,35 L 70,34 C 69,24 44,23 39,35 Z"),
            Fill = HairBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.7
        };
        headCanvas.Children.Add(hairBack);

        // Short side braid with colorful bead
        var braid = new Path
        {
            Data = Geometry.Parse("M 37,43 Q 33,51 35,59"),
            Stroke = HairBrush,
            StrokeThickness = 5.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        headCanvas.Children.Add(braid);

        var bead = new Ellipse
        {
            Width = 5.5,
            Height = 5.5,
            Fill = TurquoiseBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.1
        };
        Canvas.SetLeft(bead, 32.3);
        Canvas.SetTop(bead, 54);
        headCanvas.Children.Add(bead);
    }

    private static void BuildHairFrontAndHeadband(Canvas headCanvas)
    {
        // Patterned headband across forehead
        var band = new Path
        {
            Data = Geometry.Parse("M 34,27 Q 55,22 75,27 L 75,32.5 Q 55,27.5 34,32.5 Z"),
            Fill = TurquoiseBrush,
            Stroke = OutlineBrush,
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round
        };
        headCanvas.Children.Add(band);

        // Small geometric crimson diamonds along headband
        var d1 = new Polygon
        {
            Points = new PointCollection { new(43, 28.5), new(46, 26.8), new(49, 28.5), new(46, 30.2) },
            Fill = CrimsonBrush
        };
        var d2 = new Polygon
        {
            Points = new PointCollection { new(52, 27.6), new(55, 25.9), new(58, 27.6), new(55, 29.3) },
            Fill = BeadGoldBrush
        };
        var d3 = new Polygon
        {
            Points = new PointCollection { new(61, 28.5), new(64, 26.8), new(67, 28.5), new(64, 30.2) },
            Fill = CrimsonBrush
        };
        headCanvas.Children.Add(d1);
        headCanvas.Children.Add(d2);
        headCanvas.Children.Add(d3);

        // Cute tiny hair tufts over band edge
        var tuft = new Path
        {
            Data = Geometry.Parse("M 51,21 Q 54,15 58,20"),
            Stroke = HairBrush,
            StrokeThickness = 3.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        headCanvas.Children.Add(tuft);
    }

    private static SolidColorBrush FreezeBrush(string hex, byte alpha = 255)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        color.A = alpha;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
