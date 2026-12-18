using NUnit.Framework;
using OIS.Core;

namespace OIS.Tests.EditMode
{
    public class ModelMathTests
    {
        [Test]
        public void ComputeUniformScaleForTargetHeight_ScalesAccurately()
        {
            float scale = ModelMath.ComputeUniformScaleForTargetHeight(2.0f, 0.82f);
            Assert.AreEqual(0.41f, scale, 1e-4f);
        }

        [Test]
        public void ComputeBottomCenterOffset_AlignsPivotToFloorCenter()
        {
            var offset = ModelMath.ComputeBottomCenterOffset(minY: -0.5f, centerX: 0.25f, centerZ: -0.1f, uniformScale: 2.0f);
            Assert.AreEqual(-0.5f, offset.OffsetX, 1e-4f);
            Assert.AreEqual(1.0f, offset.OffsetY, 1e-4f);
            Assert.AreEqual(0.2f, offset.OffsetZ, 1e-4f);
        }

        [Test]
        public void Units_MetersToCmAndFormatDimensions_ConvertsCorrectly()
        {
            Assert.AreEqual(82f, Units.MetersToCm(0.82f), 1e-3f);
            Assert.AreEqual("85 x 78 x 82 cm", Units.FormatDimensionsCm(0.85f, 0.78f, 0.82f));
        }

        [Test]
        public void Units_ClampScale_EnforcesHalfToDoubleLimits()
        {
            Assert.AreEqual(0.5f, Units.ClampScale(0.1f), 1e-4f);
            Assert.AreEqual(2.0f, Units.ClampScale(3.5f), 1e-4f);
            Assert.AreEqual(1.25f, Units.ClampScale(1.25f), 1e-4f);
            Assert.AreEqual(1.0f, Units.ClampScale(float.NaN), 1e-4f);
        }
    }
}
