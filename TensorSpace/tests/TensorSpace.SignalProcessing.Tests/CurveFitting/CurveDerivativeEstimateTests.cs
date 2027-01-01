using System.Collections.Immutable;

using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.3 §3.4 (R-1…R-6): the version-4 derivative inventory, its closed forms, the opt-in
// extrapolation charges and the version-selection rule. The accepted v2/v3 evaluation figures are
// asserted unchanged in the same test so no accepted boundary test can observe a moved figure.
public class CurveDerivativeEstimateTests
{
    [Fact]
    public void DerivativeEstimatesUseTheNewVersionMarker()
    {
        Assert.Equal(4, CurveResourceEstimator.DerivativeEstimateVersion);
        Assert.Equal(4, CurveResourceEstimator.ExtrapolationExtraWorkPerCoordinate);
        Assert.Equal(64, CurveResourceEstimator.WarningInventoryBytes);

        Assert.True(
            2 == CurveResourceEstimator.SelectedEvaluationVersion(1),
            "the accepted frozen evaluation marker is unchanged");
        Assert.True(
            3 == CurveResourceEstimator.SelectedEvaluationVersion(0),
            "the accepted current evaluation marker is unchanged");
    }

    [Fact]
    public void AcceptedEvaluationFiguresRemainUnchanged()
    {
        Assert.Equal(9L, CurveResourceEstimator.ScalarEvaluationWork());
        Assert.Equal(480L, CurveResourceEstimator.ScalarEvaluationMemoryBytes());
        Assert.Equal(68L, CurveResourceEstimator.BatchEvaluationWork(4));
        Assert.Equal(432L, CurveResourceEstimator.BatchEvaluationMemoryBytes(4));
    }

    [Fact]
    public void RetainedDerivativeTermsMatchTheInventory()
    {
        Assert.Equal(0L, CurveResourceEstimator.RetainedDerivativeTerms(0, 1));
        Assert.Equal(0L, CurveResourceEstimator.RetainedDerivativeTerms(0, 2));
        Assert.Equal(0L, CurveResourceEstimator.RetainedDerivativeTerms(1, 2));
        Assert.Equal(1L, CurveResourceEstimator.RetainedDerivativeTerms(1, 1));
        Assert.Equal(2L, CurveResourceEstimator.RetainedDerivativeTerms(2, 1));
        Assert.Equal(1L, CurveResourceEstimator.RetainedDerivativeTerms(2, 2));
        Assert.Equal(62L, CurveResourceEstimator.RetainedDerivativeTerms(62, 1));
        Assert.Equal(61L, CurveResourceEstimator.RetainedDerivativeTerms(62, 2));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => CurveResourceEstimator.RetainedDerivativeTerms(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CurveResourceEstimator.RetainedDerivativeTerms(2, -1));
    }

    [Fact]
    public void DerivativeWorkMatchesTheClosedFormAcrossTheBoundaryTable()
    {
        // W(d, k) = (2p + 5) + 7 max(0, p - k) + 4k + 11 with p = d + 1.
        (int, int, long)[] foreachSet1 = [ (0, 1, 22L), (0, 2, 26L), (1, 1, 31L), (1, 2, 28L), (2, 1, 40L), (2, 2, 37L), (3, 1, 49L), (3, 2, 46L), (6, 1, 76L), (6, 2, 73L), (10, 1, 112L), (10, 2, 109L), (62, 1, 580L), (62, 2, 577L)];
        foreach ((int degree, int order, long work) in foreachSet1)
        {
            Assert.Equal(work, CurveResourceEstimator.ScalarDerivativeWork(degree, order));
            long terms = (long)degree + 1L;
            long retained = CurveResourceEstimator.RetainedDerivativeTerms(degree, order);
            Assert.Equal(
                (2L * terms + 5L) + (7L * retained) + (4L * order) + 11L,
                CurveResourceEstimator.ScalarDerivativeWork(degree, order));
            Assert.True(CurveResourceEstimator.ScalarDerivativeWork(degree, order) != (2L * terms) + (2L * order) + 6L, "the withdrawn under-count must not be the published figure");
        }
    }

    [Fact]
    public void DerivativeMemoryMatchesTheClosedFormAcrossTheBoundaryTable()
    {
        // F158: M(d, k) = 480 + 16 max(0, p - k) + 64, i.e. the accepted scalar wrapper plus BOTH
        // retained coefficient sequences (the unscaled sequence and the prescaled attempt) plus the
        // bounded warning inventory.
        (int, int, long)[] foreachSet2 = [ (0, 1, 544L), (0, 2, 544L), (1, 1, 560L), (1, 2, 544L), (2, 1, 576L), (2, 2, 560L), (3, 1, 592L), (3, 2, 576L), (6, 1, 640L), (6, 2, 624L), (10, 1, 704L), (10, 2, 688L), (62, 1, 1_536L), (62, 2, 1_520L)];
        foreach ((int degree, int order, long memory) in foreachSet2)
        {
            Assert.Equal(memory, CurveResourceEstimator.ScalarDerivativeMemoryBytes(degree, order));
            long retained = CurveResourceEstimator.RetainedDerivativeTerms(degree, order);
            Assert.Equal(
                480L + (16L * retained) + 64L,
                CurveResourceEstimator.ScalarDerivativeMemoryBytes(degree, order));
        }
    }

    [Fact]
    public void DerivativeMemoryCoversBothRetainedCoefficientSequences()
    {
        Assert.Equal(2, CurveResourceEstimator.RetainedDerivativeSequences);

        int[] foreachSet2b = [0, 1, 2, 3, 6, 10, 62];
        foreach (int degree in foreachSet2b)
        {
            int[] foreachSet2c = [1, 2];
            foreach (int order in foreachSet2c)
            {
                long retained = CurveResourceEstimator.RetainedDerivativeTerms(degree, order);
                Assert.Equal(
                    (8L * CurveResourceEstimator.RetainedDerivativeSequences * retained)
                        + CurveResourceEstimator.WarningInventoryBytes,
                    CurveResourceEstimator.DerivativeDeltaMemoryBytes(degree, order));
                Assert.True(
                    CurveResourceEstimator.DerivativeDeltaMemoryBytes(degree, order)
                        >= (8L * retained) + CurveResourceEstimator.WarningInventoryBytes,
                    "the single-sequence figure of the accepted draft is a lower bound that is now withdrawn");
            }
        }

        Assert.Equal(
            1_056L,
            CurveResourceEstimator.DerivativeDeltaMemoryBytes(62, 1));
        Assert.Equal(
            1_040L,
            CurveResourceEstimator.DerivativeDeltaMemoryBytes(62, 2));
    }

    [Fact]
    public void DerivativeEstimatesAreTheSumOfTheAcceptedAndDeltaRows()
    {
        int[] foreachSet3 = [0, 1, 2, 3, 6, 10, 62];
        foreach (int degree in foreachSet3)
        {
            int[] foreachSet4 = [1, 2];
            foreach (int order in foreachSet4)
            {
                Assert.Equal(
                    CurveResourceEstimator.ScalarEvaluationWork(degree)
                        + CurveResourceEstimator.DerivativeDeltaWork(degree, order),
                    CurveResourceEstimator.ScalarDerivativeWork(degree, order));
                Assert.Equal(
                    CurveResourceEstimator.ScalarEvaluationMemoryBytes()
                        + CurveResourceEstimator.DerivativeDeltaMemoryBytes(degree, order),
                    CurveResourceEstimator.ScalarDerivativeMemoryBytes(degree, order));
            }
        }
    }

    [Fact]
    public void ExtrapolationChargesAreDerivedFromTheAcceptedFigures()
    {
        int[] foreachSet5 = [0, 1, 2, 3, 62];
        foreach (int degree in foreachSet5)
        {
            Assert.Equal(
                CurveResourceEstimator.ScalarEvaluationWork(degree) + 4L,
                CurveResourceEstimator.ScalarExtrapolationWork(degree));
        }

        Assert.Equal(544L, CurveResourceEstimator.ScalarExtrapolationMemoryBytes());

        int[] foreachSet6 = [0, 1, 4, 37];
        foreach (int count in foreachSet6)
        {
            Assert.Equal(
                (9L + 4L) * count + 32L,
                CurveResourceEstimator.BatchExtrapolationWork(count));
            Assert.Equal(
                (32L * count) + 304L + 64L,
                CurveResourceEstimator.BatchExtrapolationMemoryBytes(count));
        }

        Assert.Equal(
            CurveResourceEstimator.BatchEvaluationWork(4) + (4L * 4L),
            CurveResourceEstimator.BatchExtrapolationWork(4));
        Assert.Equal(
            CurveResourceEstimator.BatchEvaluationMemoryBytes(4) + 64L,
            CurveResourceEstimator.BatchExtrapolationMemoryBytes(4));
    }

    [Fact]
    public void VersionSelectionKeepsTheDefaultPathUnchanged()
    {
        int[] foreachSet7 = [0, 1, 2, 3, 62];
        foreach (int degree in foreachSet7)
        {
            Assert.True(CurveResourceEstimator.SelectedEstimateVersion(degree, 0, false) == CurveResourceEstimator.SelectedEvaluationVersion(degree), "the value path with the default policy keeps the accepted rule exactly");

            Assert.Equal(
                CurveResourceEstimator.DerivativeEstimateVersion,
                CurveResourceEstimator.SelectedEstimateVersion(degree, 1, false));
            Assert.Equal(
                CurveResourceEstimator.DerivativeEstimateVersion,
                CurveResourceEstimator.SelectedEstimateVersion(degree, 2, false));
            Assert.True(CurveResourceEstimator.SelectedEstimateVersion(degree, 0, true) == CurveResourceEstimator.DerivativeEstimateVersion, "an explicitly allowed extrapolation selects the new marker");
        }
    }

    [Fact]
    public void LargeDerivativeEstimatesStayInsideTheAdmissionComparisonRange()
    {
        Assert.Equal(9_000_022L, CurveResourceEstimator.ScalarDerivativeWork(1_000_000, 1));
        Assert.Equal(16_000_544L, CurveResourceEstimator.ScalarDerivativeMemoryBytes(1_000_000, 1));
        Assert.Equal(9_000_019L, CurveResourceEstimator.ScalarDerivativeWork(1_000_000, 2));
        Assert.Equal(16_000_528L, CurveResourceEstimator.ScalarDerivativeMemoryBytes(1_000_000, 2));
        Assert.True(
            CurveResourceEstimator.ScalarDerivativeWork(1_000_000, 1) < long.MaxValue,
            "a large estimate is a finite figure that admission can compare against MaxIterations");
    }
}
