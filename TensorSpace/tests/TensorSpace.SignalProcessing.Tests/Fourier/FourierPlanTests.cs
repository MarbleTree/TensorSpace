using System.Numerics;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

// F36: the production allocation-free planning helper is exercised directly at the boundary lengths.
// No array of transform size is allocated by these facts; the helper itself is allocation-free.
public sealed class FourierPlanTests
{
    // requiredInternalLength is the vendor's minimum working length: N for radix-2, 2N-1 for Bluestein.
    private static void AssertEligible(int length, FourierBackendPath backendPath, long requiredInternalLength, int internalTransformLength, long workUnits, long memoryBytes)
    {
        FourierTransformPlan plan = FourierTransformPlan.Create(length);
        Assert.Equal(FourierPlanStatus.Eligible, plan.Status);
        Assert.Equal(backendPath, plan.BackendPath);
        Assert.Equal(requiredInternalLength, plan.RequiredInternalLength);
        Assert.Equal(internalTransformLength, plan.InternalTransformLength);
        Assert.Equal(workUnits, plan.WorkUnits);
        Assert.Equal(memoryBytes, plan.MemoryBytes);
    }

    [Fact]
    public void LengthOneIsARadixTwoIdentityPlan()
    {
        AssertEligible(1, FourierBackendPath.Radix2, 1L, 1, 6L, 1056L);
    }

    [Fact]
    public void SmallPowerOfTwoLengthsUseTheRadixTwoPlan()
    {
        AssertEligible(2, FourierBackendPath.Radix2, 2L, 2, 14L, 1088L);
        AssertEligible(4, FourierBackendPath.Radix2, 4L, 4, 32L, 1152L);
        AssertEligible(8, FourierBackendPath.Radix2, 8L, 8, 72L, 1280L);
        AssertEligible(16, FourierBackendPath.Radix2, 16L, 16, 160L, 1536L);
        AssertEligible(1024, FourierBackendPath.Radix2, 1024L, 1024, 16384L, 33792L);
    }

    [Fact]
    public void OddAndEvenNonPowerOfTwoLengthsUseTheBluesteinPlan()
    {
        AssertEligible(3, FourierBackendPath.Bluestein, 5L, 8, 145L, 1424L);
        AssertEligible(5, FourierBackendPath.Bluestein, 9L, 16, 327L, 1776L);
        AssertEligible(6, FourierBackendPath.Bluestein, 11L, 16, 334L, 1824L);
        AssertEligible(7, FourierBackendPath.Bluestein, 13L, 16, 341L, 1872L);
        AssertEligible(1023, FourierBackendPath.Bluestein, 2045L, 2048, 87037L, 115664L);
        AssertEligible(1025, FourierBackendPath.Bluestein, 2049L, 4096, 179211L, 181296L);
    }

    [Fact]
    public void TheLargestSupportedLengthIsARadixTwoPlan()
    {
        AssertEligible(536870912, FourierBackendPath.Radix2, 536870912L, 536870912, 18790481920L, 17179870208L);
    }

    [Fact]
    public void TheLargestSupportedBluesteinLengthNeedsTheVendorInternalLimit()
    {
        AssertEligible(536870911, FourierBackendPath.Bluestein, 1073741821L, 1073741824, 106837311485L, 60129543120L);
    }

    [Fact]
    public void LengthsBeyondTheSupportedLimitAreRejectedWithoutAnEstimate()
    {
        foreach (int length in new int[] { 536870913, 1073741824, int.MaxValue })
        {
            FourierTransformPlan plan = FourierTransformPlan.Create(length);
            Assert.Equal(FourierPlanStatus.ExceedsSupportedLength, plan.Status);
            Assert.Equal(0, plan.InternalTransformLength);
            Assert.Equal(0L, plan.WorkUnits);
            Assert.Equal(0L, plan.MemoryBytes);
            Assert.Equal((long)length, plan.RequiredInternalLength);
        }
    }

    [Fact]
    public void NonPositiveLengthsAreRejectedWithoutAnEstimate()
    {
        foreach (int length in new int[] { 0, -1, int.MinValue })
        {
            FourierTransformPlan plan = FourierTransformPlan.Create(length);
            Assert.Equal(FourierPlanStatus.ExceedsSupportedLength, plan.Status);
            Assert.Equal(0, plan.InternalTransformLength);
            Assert.Equal(0L, plan.WorkUnits);
            Assert.Equal(0L, plan.MemoryBytes);
            Assert.Equal((long)length, plan.RequiredInternalLength);
        }
    }

    [Fact]
    public void ThePlanAgreesWithTheProductionTransformAtBoundaryLengths()
    {
        int[] lengths = [1, 2, 3, 8, 1023, 1024, 1025];
        foreach (int length in lengths)
        {
            FourierTransformPlan plan = FourierTransformPlan.Create(length);
            Complex[] input = FourierReference.Deterministic(length, length + 17);
            NumericResult<FourierTransformResult> result = new FourierTransform().Forward(
                input,
                FourierNormalization.Orthonormal,
                new NumericContext(budget: new NumericBudget(8_000_000, 512, null))
            );

            Assert.True(result.IsSuccess);
            Assert.Equal(plan.BackendPath, result.Value.BackendPath);
            Assert.Equal(plan.InternalTransformLength, result.Value.InternalTransformLength);
        }
    }
}
