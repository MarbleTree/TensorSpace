using System.Collections.Immutable;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.CurveFitting;

namespace TensorSpace.SignalProcessing.Tests.CurveFitting;

// T7.2 section 4.5 (docs/T7.2-CP0-DESIGN.md): the v3 admission boundaries at the degree-dependent
// shapes, plus the retention surcharges of section 4.3 applied to a degree-one fit, which selects
// v3 because retention is not None. Memory budget 1 MiB, work budget MaxIterations = 3_000_000;
// admission is estimate <= budget and rejection is strict >.
public class CurveFitPolynomialResourceTests
{
    private readonly CurveRegressor _regressor = new();

    private const int BoundaryWorkBudget = 3_000_000;

    private static ObservationSet CreateObservations(int count)
    {
        double[] coordinates = new double[count];
        double[] responses = new double[count];
        for (int index = 0; index < count; index++)
        {
            coordinates[index] = index % 97;
            responses[index] = (index % 11) - 5;
        }

        return new(coordinates, responses, "sample", "unit");
    }

    private static NumericContext MemoryBoundaryContext()
    {
        return new NumericContext(budget: new NumericBudget(BoundaryWorkBudget, 1, TimeSpan.FromSeconds(30)));
    }

    private static NumericContext WorkBoundaryContext()
    {
        return new NumericContext(budget: new NumericBudget(BoundaryWorkBudget, 16, TimeSpan.FromSeconds(30)));
    }

    private void ExpectAdmitted(int degree, int sampleCount, CurveSingularValueRetention retention, NumericContext context)
    {
        CurveFitOptions options = new CurveFitOptions(degree: degree) with { SingularValueRetention = retention };
        NumericResult<CurveFitResult> fit = _regressor.Fit(CreateObservations(sampleCount), options, context);
        Assert.True(fit.IsSuccess || fit.ErrorCode != CurveFitErrorCodes.ResourceBudgetExceeded, "the v3 estimate is within the budget");
    }

    private void ExpectRejected(int degree, int sampleCount, CurveSingularValueRetention retention, NumericContext context)
    {
        CurveFitOptions options = new CurveFitOptions(degree: degree) with { SingularValueRetention = retention };
        NumericResult<CurveFitResult> fit = _regressor.Fit(CreateObservations(sampleCount), options, context);
        Assert.True(!fit.IsSuccess && fit.ErrorCode == CurveFitErrorCodes.ResourceBudgetExceeded, "the v3 estimate exceeds the budget");
    }

    [Fact]
    public void MemoryBoundary_DegreeZero()
    {
        // 112N + 2440 crosses 1 MiB between N = 9340 (1048520) and N = 9341 (1048632).
        ExpectAdmitted(0, 9_340, CurveSingularValueRetention.None, MemoryBoundaryContext());
        ExpectRejected(0, 9_341, CurveSingularValueRetention.None, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_DegreeTwo()
    {
        // 160N + 2968 crosses 1 MiB between N = 6535 (1048568) and N = 6536 (1048728).
        ExpectAdmitted(2, 6_535, CurveSingularValueRetention.None, MemoryBoundaryContext());
        ExpectRejected(2, 6_536, CurveSingularValueRetention.None, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_DegreeThree()
    {
        // 184N + 3352 crosses 1 MiB between N = 5680 (1048472) and N = 5681 (1048656).
        ExpectAdmitted(3, 5_680, CurveSingularValueRetention.None, MemoryBoundaryContext());
        ExpectRejected(3, 5_681, CurveSingularValueRetention.None, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_DegreeSix()
    {
        // 256N + 4984 crosses 1 MiB between N = 4076 (1048440) and N = 4077 (1048696).
        ExpectAdmitted(6, 4_076, CurveSingularValueRetention.None, MemoryBoundaryContext());
        ExpectRejected(6, 4_077, CurveSingularValueRetention.None, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_DegreeTen()
    {
        // 352N + 8280 crosses 1 MiB between N = 2955 (1048440) and N = 2956 (1048792).
        ExpectAdmitted(10, 2_955, CurveSingularValueRetention.None, MemoryBoundaryContext());
        ExpectRejected(10, 2_956, CurveSingularValueRetention.None, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_DegreeOneSelectsV3WhenRetentionIsEnabled()
    {
        // The accepted v2 boundary 112N + 2488 is asserted by CurveFitResourceTests for
        // degree one with retention None. With retention enabled the fit selects v3, so the
        // degree-one figure is 136N + 2664 plus the retention surcharge of section 4.3.
        // Extrema adds 112 bytes, giving 136N + 2776: admitted at N = 7689 (1048480),
        // rejected at N = 7690 (1048616).
        ExpectAdmitted(1, 7_689, CurveSingularValueRetention.Extrema, MemoryBoundaryContext());
        ExpectRejected(1, 7_690, CurveSingularValueRetention.Extrema, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_DegreeOneFullArrayAddsTheArrayCharge()
    {
        // FullArray adds 8p + 128 = 144 bytes at p = 2, giving 136N + 2808: admitted at
        // N = 7689 (1048512), rejected at N = 7690 (1048648).
        ExpectAdmitted(1, 7_689, CurveSingularValueRetention.FullArray, MemoryBoundaryContext());
        ExpectRejected(1, 7_690, CurveSingularValueRetention.FullArray, MemoryBoundaryContext());
    }

    [Fact]
    public void MemoryBoundary_RetentionLowersTheDegreeTwoCeiling()
    {
        // Section 4.5: Extrema gives 160N + 3080 (admitted 6534, rejected 6535) and
        // FullArray gives 160N + 3120 (admitted 6534, rejected 6535).
        ExpectAdmitted(2, 6_534, CurveSingularValueRetention.Extrema, MemoryBoundaryContext());
        ExpectRejected(2, 6_535, CurveSingularValueRetention.Extrema, MemoryBoundaryContext());
        ExpectAdmitted(2, 6_534, CurveSingularValueRetention.FullArray, MemoryBoundaryContext());
        ExpectRejected(2, 6_535, CurveSingularValueRetention.FullArray, MemoryBoundaryContext());
    }

    [Fact]
    public void WorkBoundary_DegreeZero()
    {
        // 95N + 167 crosses 3_000_000 between N = 31577 (2999982) and N = 31578 (3000077).
        ExpectAdmitted(0, 31_577, CurveSingularValueRetention.None, WorkBoundaryContext());
        ExpectRejected(0, 31_578, CurveSingularValueRetention.None, WorkBoundaryContext());
    }

    [Fact]
    public void WorkBoundary_DegreeTwo()
    {
        // 153N + 369 crosses 3_000_000 between N = 19605 (2999934) and N = 19606 (3000087).
        ExpectAdmitted(2, 19_605, CurveSingularValueRetention.None, WorkBoundaryContext());
        ExpectRejected(2, 19_606, CurveSingularValueRetention.None, WorkBoundaryContext());
    }

    [Fact]
    public void WorkBoundary_DegreeSix()
    {
        // 341N + 2429 crosses 3_000_000 between N = 8790 (2999819) and N = 8791 (3000160).
        ExpectAdmitted(6, 8_790, CurveSingularValueRetention.None, WorkBoundaryContext());
        ExpectRejected(6, 8_791, CurveSingularValueRetention.None, WorkBoundaryContext());
    }

    [Fact]
    public void WorkBoundary_DegreeOneCarriesTheOrderingCharge()
    {
        // 121N + 229 plus the Extrema ordering charge of P-9 (p - 1 = 1 unit), giving
        // 121N + 230: admitted at N = 24791 (2999941), rejected at N = 24792 (3000062).
        ExpectAdmitted(1, 24_791, CurveSingularValueRetention.Extrema, WorkBoundaryContext());
        ExpectRejected(1, 24_792, CurveSingularValueRetention.Extrema, WorkBoundaryContext());
    }
}
