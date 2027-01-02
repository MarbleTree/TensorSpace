using System;
using System.Collections.Generic;
using System.Linq;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.4 step 5 (docs/T7.4-IMPLEMENTATION-PLAN.md): the version-5 resource estimate. Every literal below is
// the figure the independent reference generator machine-derives from the itemized inventory
// (scripts/t7-4-cp0-numerical-reference.py, GUARD-RESOURCE-ESTIMATOR-V5), so the C# closed form and the
// reference are checked against the same published numbers rather than against each other.
public class CurveFitQualityEstimateTests
{
    // The generator's unit-spelling total: observations independent + observations dependent + fit
    // independent + fit dependent, which is 104 for the reference fixtures.
    private const long UnitSum = 104L;

    [Fact]
    public void TheAnalysisEstimateVersionIsFiveAndTheAcceptedVersionsAreUntouched()
    {
        Assert.Equal(5, CurveResourceEstimator.AnalysisEstimateVersion);
        Assert.Equal(3, CurveResourceEstimator.EstimateVersion);
        Assert.Equal(2, CurveResourceEstimator.FrozenEstimateVersion);
        Assert.Equal(4, CurveResourceEstimator.DerivativeEstimateVersion);

        // Accepted v4 figures, re-asserted so a version-5 addition cannot silently restate them.
        Assert.Equal(68L, CurveResourceEstimator.BatchEvaluationWork(4));
        Assert.Equal(9_000_022L, CurveResourceEstimator.ScalarDerivativeWork(1_000_000, 1));
        Assert.Equal(9_000_019L, CurveResourceEstimator.ScalarDerivativeWork(1_000_000, 2));
    }

    [Fact]
    public void TheClosedFormMatchesEveryMachineDerivedReferenceRow()
    {
        // (label, selection, predicate tier, N, published work, published memory) exactly as the
        // GUARD-RESOURCE-ESTIMATOR-V5 rows publish them.
        (string, CurveFitQualitySelection, bool, int, long, long)[] rows =
            [
                ("all four, identity tier", CurveFitQualitySelection.All, false, 100, 77_899L, 6_672L),
                ("all four, predicate tier", CurveFitQualitySelection.All, true, 100, 78_499L, 6_672L),
                ("all four, degree-62 shape, predicate tier", CurveFitQualitySelection.All, true, 63, 66_326L, 6_672L),
                ("SSE + MAE", CurveFitQualitySelection.SumOfResidualSquares | CurveFitQualitySelection.MeanAbsoluteError, false, 100, 29_154L, 3_160L),
                ("SST only, predicate tier", CurveFitQualitySelection.TotalSumOfSquares, true, 100, 36_462L, 4_768L),
                ("SST only, identity tier", CurveFitQualitySelection.TotalSumOfSquares, false, 63, 27_759L, 4_768L),
                ("R-squared only, predicate tier", CurveFitQualitySelection.CoefficientOfDetermination, true, 2, 14_495L, 6_392L),
                ("SSE only", CurveFitQualitySelection.SumOfResidualSquares, false, 2, 9_281L, 2_880L),
                ("None", CurveFitQualitySelection.None, false, 100, 96L, 736L),
            ];

        foreach (var row in rows)
        {
            Assert.Equal(row.Item5, CurveResourceEstimator.AnalysisWorkUnits(row.Item4, UnitSum, row.Item2, row.Item3));
            Assert.Equal(row.Item6, CurveResourceEstimator.AnalysisMemoryBytes(row.Item2));
        }
    }

    [Fact]
    public void TheSourceMomentChargeIsTheAcceptedHelpersBoundedWork()
    {
        // Condition C: 210 per element is ExactBinary64Accumulator.TryAdd (one decode, 34 term-buffer
        // zeroings, 2 term-limb writes, one sign decode and negate, the worst-case opposite-sign arm of
        // 34 comparisons + 34 subtractions + 34 copies, and one loop step = 141) plus FixedBinary64Math
        // .TryAddSquare (one decode, one mantissa square, 67 accumulated limbs = 69). The CP0-R3 figure of
        // 104 counted limb lengths only and is superseded.
        long tryAdd = 1 + 34 + 2 + 1 + ((34 + 34 + 34) + 1);
        long addSquare = 1 + 1 + 67;
        Assert.Equal(141L, tryAdd);
        Assert.Equal(69L, addSquare);
        Assert.Equal(210L, tryAdd + addSquare);
        Assert.Equal(210L, CurveResourceEstimator.AnalysisSourceMomentWorkUnitsPerElement);
    }

    [Fact]
    public void TheRationalConversionChargeIsTheConvertersBoundedSearch()
    {
        // Condition C: the charge is the converter's bounded search, comparison and limb-processing
        // operations, never the 68-limb workspace length. FindRationalFloor runs at most 63 iterations of
        // 141 units and the final midpoint comparison costs 140, which is 9023 per unsigned conversion;
        // the signed path used for R-squared is 63 * 137 + 136 = 8767.
        long unsignedIteration = 1 + 3 + 68 + 68 + 1;
        long unsignedMidpoint = 1 + 3 + 68 + 68;
        long signedIteration = 1 + 67 + 68 + 1;
        long signedMidpoint = 1 + 67 + 68;
        Assert.Equal(141L, unsignedIteration);
        Assert.Equal(140L, unsignedMidpoint);
        Assert.Equal(137L, signedIteration);
        Assert.Equal(136L, signedMidpoint);
        Assert.Equal(9_023L, (63L * unsignedIteration) + unsignedMidpoint);
        Assert.Equal(8_767L, (63L * signedIteration) + signedMidpoint);
        Assert.Equal(9_023L, CurveResourceEstimator.AnalysisUnsignedRationalConversionWorkUnits);
        Assert.Equal(8_767L, CurveResourceEstimator.AnalysisSignedRationalConversionWorkUnits);
    }

    [Fact]
    public void TheMemoryRowsIncludeEveryHelperScratchAndBothSimultaneousBuffers()
    {
        // Condition C: the signed source-moment row carries the two potentially simultaneous 34-limb
        // stack buffers inside ExactBinary64Accumulator.Update (544 bytes together), which the CP0-R3
        // inventory omitted.
        Assert.Equal(552L, 536L + 16L);
        Assert.Equal(1_368L, 536L + 272L + 544L + 16L);
        Assert.Equal(280L, 272L + 8L);
        Assert.Equal(568L, 544L + 24L);
        Assert.Equal(552L, CurveResourceEstimator.AnalysisResidualSquareMemoryBytes);
        Assert.Equal(1_368L, CurveResourceEstimator.AnalysisSourceMomentMemoryBytes);
        Assert.Equal(280L, CurveResourceEstimator.AnalysisAbsoluteDeviationMemoryBytes);
        Assert.Equal(568L, CurveResourceEstimator.AnalysisConversionWorkspaceMemoryBytes);
        Assert.Equal(1_072L, CurveResourceEstimator.AnalysisCentralMomentScratchMemoryBytes);
        Assert.Equal(1_072L, CurveResourceEstimator.AnalysisR2ScratchMemoryBytes);
    }

    [Fact]
    public void TheCombinedPathChargesTheRecompositionAndBothConversions()
    {
        // F168/I-21: the accepted R-squared owner recomputes C itself, so the composition is charged twice
        // when SST and R-squared are both selected, once through the unsigned conversion and once through
        // the signed conversion.
        long combined = CurveResourceEstimator.AnalysisWorkUnits(8, UnitSum, CurveFitQualitySelection.TotalSumOfSquares | CurveFitQualitySelection.CoefficientOfDetermination, true);
        long expected = 96L
            + (2L * UnitSum) + (3L * 8L) + 4_623L
            + (6L * 8L) + 12L
            + (6L * 8L)
            + (210L * 8L)
            + (69L * 8L)
            + 201L + 8_767L
            + 4_623L
            + 9_023L;
        Assert.Equal(expected, combined);
    }

    [Fact]
    public void WorkIsLinearInTheObservationCountWhileMemoryIsConstant()
    {
        // R-2: the operation allocates fixed-size limb buffers only and never allocates per observation,
        // so the work charge grows with N while the memory charge is a function of the selection alone.
        foreach (var selection in AllSelections())
        {
            if (selection == CurveFitQualitySelection.None)
            {
                continue;
            }

            long memory = CurveResourceEstimator.AnalysisMemoryBytes(selection);
            long smallWork = CurveResourceEstimator.AnalysisWorkUnits(2, UnitSum, selection, false);
            long largeWork = CurveResourceEstimator.AnalysisWorkUnits(4_097, UnitSum, selection, false);
            Assert.True(largeWork > smallWork, "the work charge must grow with the observation count");
            Assert.True(memory > 0 && memory <= 6_672L, "the memory charge must depend on the selection only");
        }

        Assert.Equal(6_672L, CurveResourceEstimator.AnalysisMemoryBytes(CurveFitQualitySelection.All));
    }

    [Fact]
    public void TheMemoryCeilingStaysBelowOneMegabyte()
    {
        // The whole selection lattice, so the accepted MaxMemoryMegabytes = 1 budget admits every
        // executable request.
        long ceiling = 0;
        foreach (var selection in AllSelections())
        {
            ceiling = Math.Max(ceiling, CurveResourceEstimator.AnalysisMemoryBytes(selection));
        }

        Assert.Equal(6_672L, ceiling);
        Assert.True(ceiling < 1_048_576L, "the ceiling must stay below one megabyte");
    }

    [Fact]
    public void WorkIsMonotoneInTheSelectionAndInTheTier()
    {
        // Adding a metric can never lower the charge, and an explicit predicate request costs exactly
        // the ordered coordinate comparison plus the residual predicate: 6 units per element.
        CurveFitQualitySelection[] bits =
            [
                CurveFitQualitySelection.SumOfResidualSquares,
                CurveFitQualitySelection.TotalSumOfSquares,
                CurveFitQualitySelection.CoefficientOfDetermination,
                CurveFitQualitySelection.MeanAbsoluteError,
            ];
        foreach (var bit in bits)
        {
            Assert.True(
                CurveResourceEstimator.AnalysisWorkUnits(50, UnitSum, bit, false) > CurveResourceEstimator.AnalysisWorkUnits(50, UnitSum, CurveFitQualitySelection.None, false),
                "a selected metric must charge more than nothing");
            Assert.True(
                CurveResourceEstimator.AnalysisWorkUnits(50, UnitSum, CurveFitQualitySelection.All, false) >= CurveResourceEstimator.AnalysisWorkUnits(50, UnitSum, bit, false),
                "the full selection must dominate any single metric");
        }

        foreach (var selection in AllSelections())
        {
            if ((selection & (CurveFitQualitySelection.TotalSumOfSquares | CurveFitQualitySelection.CoefficientOfDetermination)) == 0)
            {
                continue;
            }

            Assert.Equal(
                CurveResourceEstimator.AnalysisWorkUnits(50, UnitSum, selection, false) + (6L * 50L),
                CurveResourceEstimator.AnalysisWorkUnits(50, UnitSum, selection, true));
        }
    }

    [Fact]
    public void SstOnlyNoLongerChargesTheR2Scratch()
    {
        // The CP0-R3 inventory charged the R-squared scratch for every source-dependent request; the
        // reconciled form charges it only when R-squared itself is selected.
        Assert.Equal(4_768L, CurveResourceEstimator.AnalysisMemoryBytes(CurveFitQualitySelection.TotalSumOfSquares));
        Assert.Equal(6_392L, CurveResourceEstimator.AnalysisMemoryBytes(CurveFitQualitySelection.CoefficientOfDetermination));
        Assert.Equal(6_672L, CurveResourceEstimator.AnalysisMemoryBytes(CurveFitQualitySelection.All));
    }

    [Fact]
    public void TheEstimateSaturatesInsteadOfOverflowing()
    {
        Assert.Equal(long.MaxValue, CurveResourceEstimator.AnalysisWorkUnits(int.MaxValue, long.MaxValue, CurveFitQualitySelection.All, true));
        Assert.Equal(long.MaxValue, CurveResourceEstimator.AnalysisWorkUnits(-1, 0L, CurveFitQualitySelection.All, false));
        Assert.Equal(long.MaxValue, CurveResourceEstimator.AnalysisWorkUnits(0, -1L, CurveFitQualitySelection.All, false));
        Assert.True(CurveResourceEstimator.AnalysisWorkUnits(1_000_000, UnitSum, CurveFitQualitySelection.All, true) < long.MaxValue);
    }

    private static List<CurveFitQualitySelection> AllSelections()
    {
        List<CurveFitQualitySelection> selections = [];
        for (int bits = 0; bits <= 15; bits++)
        {
            selections.Add((CurveFitQualitySelection)bits);
        }

        return selections;
    }
}
