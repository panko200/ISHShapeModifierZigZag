using SkiaSharp;
using System;
using System.ComponentModel.DataAnnotations;
using Vortice.Direct2D1;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Effects;
using Iyahon_ShapeCore;

namespace ISHShapeModifierZigZag
{
    public enum ZigZagPoints { Corner, Smooth }

    [VideoEffect("ISH 2. 適用: ジグザグ", ["シェイプISH"], ["Zig", "Zag"])]
    internal class ShapeModifierZigZagEffect : VideoEffectBase
    {
        public override string Label => "ISH 2. 適用: ジグザグ"; 
        [Display(GroupName = "ジグザグ", Name = "サイズ (振幅)")]
        [AnimationSlider("F1", "px", 0.0f, 100.0f)]
        public Animation Size { get; } = new Animation(15.0f, 0.0f, 500.0f); 

        [Display(GroupName = "ジグザグ", Name = "折り返し(密度)")]
        [AnimationSlider("F1", "", 1.0f, 50.0f)]
        public Animation Ridges { get; } = new Animation(15.0f, 1.0f, 2000.0f); 

        [Display(GroupName = "ジグザグ", Name = "ポイントの形状")]
        [EnumComboBox]
        public ZigZagPoints PointsMode { get => _pointsMode; set => Set(ref _pointsMode, value); }
        private ZigZagPoints _pointsMode = ZigZagPoints.Corner; 

        [Display(GroupName = "ジグザグ", Name = "アニメーション位相")]
        [AnimationSlider("F2", "周", -5.0f, 5.0f)]
        public Animation Phase { get; } = new Animation(0.0f, -100000.0f, 100000.0f);

        public override IEnumerable<string> CreateExoVideoFilters(int keyFrameIndex, ExoOutputDescription exoOutputDescription) => [];
        public override IVideoEffectProcessor CreateVideoEffect(IGraphicsDevicesAndContext devices) => new ShapeModifierZigZagProcessor(this);
        protected override IEnumerable<IAnimatable> GetAnimatables() => [Size, Ridges, Phase];
    }

    internal class ShapeModifierZigZagProcessor : IVideoEffectProcessor
    {
        private readonly ShapeModifierZigZagEffect _item;
        private ID2D1Image? _input;

        public ShapeModifierZigZagProcessor(ShapeModifierZigZagEffect item) { _item = item; }
        public ID2D1Image Output => _input ?? throw new NullReferenceException();
        public void SetInput(ID2D1Image? input) { _input = input; }

        public DrawDescription Update(EffectDescription desc)
        {
            if (_input == null) return desc.DrawDescription;

            long layer = desc.Layer;
            int frame = desc.ItemPosition.Frame;

            float size = (float)_item.Size.GetValue(frame, desc.ItemDuration.Frame, desc.FPS);
            float ridges = (float)_item.Ridges.GetValue(frame, desc.ItemDuration.Frame, desc.FPS);
            float phase = (float)_item.Phase.GetValue(frame, desc.ItemDuration.Frame, desc.FPS);
            ZigZagPoints pointsMode = _item.PointsMode;

            // マネージャーからパスを取得
            using var originalPath = ShapeManager.GetPath(layer, frame);
            if (originalPath == null) return desc.DrawDescription;

            using var resultPath = new SKPath { FillType = SKPathFillType.EvenOdd };

            float baseLength = Math.Max(originalPath.Bounds.Width, originalPath.Bounds.Height);
            float density = Math.Max(0.1f, ridges) / baseLength;

            // SKPathMeasureを使ってパス全体を巡回
            using var measure = new SKPathMeasure(originalPath, forceClosed: false);
            do
            {
                float pathLen = measure.Length;
                if (pathLen == 0) continue;

                float wavesInPath = Math.Max(1.0f, pathLen * density);
                int resolutionPerWave = pointsMode == ZigZagPoints.Smooth ? 20 : 4;
                int totalSteps = (int)Math.Ceiling(wavesInPath * resolutionPerWave);
                float stepDist = pathLen / totalSteps;

                using var wavePath = new SKPath();
                bool first = true;

                for (int i = 0; i <= totalSteps; i++)
                {
                    float dist = Math.Min(i * stepDist, pathLen);
                    measure.GetPositionAndTangent(dist, out SKPoint pos, out SKPoint tangent);
                    SKPoint normal = new SKPoint(-tangent.Y, tangent.X);

                    float cycle = (dist / pathLen) * wavesInPath + phase;
                    float offsetScalar = 0f;

                    if (pointsMode == ZigZagPoints.Smooth)
                    {
                        offsetScalar = size * (float)Math.Sin(cycle * Math.PI * 2);
                    }
                    else
                    {
                        float fraction = cycle - (float)Math.Floor(cycle);
                        if (fraction < 0.25f) offsetScalar = size * (fraction * 4f);
                        else if (fraction < 0.75f) offsetScalar = size * (1f - (fraction - 0.25f) * 4f);
                        else offsetScalar = size * (-1f + (fraction - 0.75f) * 4f);
                    }

                    SKPoint newPos = new SKPoint(pos.X + normal.X * offsetScalar, pos.Y + normal.Y * offsetScalar);
                    if (first) { wavePath.MoveTo(newPos); first = false; }
                    else { wavePath.LineTo(newPos); }
                }

                if (measure.IsClosed) wavePath.Close();
                resultPath.AddPath(wavePath);

            } while (measure.NextContour()); // 次のパーツ(穴など)へ

            // 変形したパスを上書き保存
            ShapeManager.SetPath(layer, frame, resultPath);

            return desc.DrawDescription;
        }

        public void ClearInput() { _input = null; }
        public void Dispose() { }
    }
}