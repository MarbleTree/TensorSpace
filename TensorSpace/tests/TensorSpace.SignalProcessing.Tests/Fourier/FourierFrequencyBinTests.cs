using TensorSpace.Core.Metadata;
using TensorSpace.SignalProcessing.FourierTransforms;

namespace TensorSpace.SignalProcessing.Tests.Fourier;

public sealed class FourierFrequencyBinTests
{
    private static FourierFrequencyUtility _utility = new FourierFrequencyUtility();

    //  Independent literal expected signed indices for every length 1..16, transcribed from the
    //  contract definition s(k) = k for k <= floor((N-1)/2), s(k) = k - N otherwise.
    private static int[] ExpectedSignedIndices(int length)
    {
        return length switch
        {
            1 => new int[] { 0 },
            2 => new int[] { 0, -1 },
            3 => new int[] { 0, 1, -1 },
            4 => new int[] { 0, 1, -2, -1 },
            5 => new int[] { 0, 1, 2, -2, -1 },
            6 => new int[] { 0, 1, 2, -3, -2, -1 },
            7 => new int[] { 0, 1, 2, 3, -3, -2, -1 },
            8 => new int[] { 0, 1, 2, 3, -4, -3, -2, -1 },
            9 => new int[] { 0, 1, 2, 3, 4, -4, -3, -2, -1 },
            10 => new int[] { 0, 1, 2, 3, 4, -5, -4, -3, -2, -1 },
            11 => new int[] { 0, 1, 2, 3, 4, 5, -5, -4, -3, -2, -1 },
            12 => new int[] { 0, 1, 2, 3, 4, 5, -6, -5, -4, -3, -2, -1 },
            13 => new int[] { 0, 1, 2, 3, 4, 5, 6, -6, -5, -4, -3, -2, -1 },
            14 => new int[] { 0, 1, 2, 3, 4, 5, 6, -7, -6, -5, -4, -3, -2, -1 },
            15 => new int[] { 0, 1, 2, 3, 4, 5, 6, 7, -7, -6, -5, -4, -3, -2, -1 },
            16 => new int[] { 0, 1, 2, 3, 4, 5, 6, 7, -8, -7, -6, -5, -4, -3, -2, -1 },
            _ => throw new ArgumentOutOfRangeException("length"),
        };
    }

    //  Independent literal conjugate-partner tables p(k) = (N - k) mod N.
    private static int[] ExpectedConjugatePartners(int length)
    {
        return length switch
        {
            1 => new int[] { 0 },
            2 => new int[] { 0, 1 },
            3 => new int[] { 0, 2, 1 },
            4 => new int[] { 0, 3, 2, 1 },
            5 => new int[] { 0, 4, 3, 2, 1 },
            6 => new int[] { 0, 5, 4, 3, 2, 1 },
            7 => new int[] { 0, 6, 5, 4, 3, 2, 1 },
            8 => new int[] { 0, 7, 6, 5, 4, 3, 2, 1 },
            _ => throw new ArgumentOutOfRangeException("length"),
        };
    }

    //  Independent literal Shift source indices out[j] = input[(j + ceil(N/2)) mod N].
    private static int[] ExpectedShiftSourceIndices(int length)
    {
        return length switch
        {
            1 => new int[] { 0 },
            2 => new int[] { 1, 0 },
            3 => new int[] { 2, 0, 1 },
            4 => new int[] { 2, 3, 0, 1 },
            5 => new int[] { 3, 4, 0, 1, 2 },
            6 => new int[] { 3, 4, 5, 0, 1, 2 },
            7 => new int[] { 4, 5, 6, 0, 1, 2, 3 },
            8 => new int[] { 4, 5, 6, 7, 0, 1, 2, 3 },
            9 => new int[] { 5, 6, 7, 8, 0, 1, 2, 3, 4 },
            10 => new int[] { 5, 6, 7, 8, 9, 0, 1, 2, 3, 4 },
            11 => new int[] { 6, 7, 8, 9, 10, 0, 1, 2, 3, 4, 5 },
            12 => new int[] { 6, 7, 8, 9, 10, 11, 0, 1, 2, 3, 4, 5 },
            _ => throw new ArgumentOutOfRangeException("length"),
        };
    }

    //  Independent literal InverseShift source indices out[j] = input[(j + floor(N/2)) mod N].
    private static int[] ExpectedInverseShiftSourceIndices(int length)
    {
        return length switch
        {
            1 => new int[] { 0 },
            2 => new int[] { 1, 0 },
            3 => new int[] { 1, 2, 0 },
            4 => new int[] { 2, 3, 0, 1 },
            5 => new int[] { 2, 3, 4, 0, 1 },
            6 => new int[] { 3, 4, 5, 0, 1, 2 },
            7 => new int[] { 3, 4, 5, 6, 0, 1, 2 },
            8 => new int[] { 4, 5, 6, 7, 0, 1, 2, 3 },
            9 => new int[] { 4, 5, 6, 7, 8, 0, 1, 2, 3 },
            10 => new int[] { 5, 6, 7, 8, 9, 0, 1, 2, 3, 4 },
            11 => new int[] { 5, 6, 7, 8, 9, 10, 0, 1, 2, 3, 4 },
            12 => new int[] { 6, 7, 8, 9, 10, 11, 0, 1, 2, 3, 4, 5 },
            _ => throw new ArgumentOutOfRangeException("length"),
        };
    }

    [Fact]
    public void Resolve_ReturnsLiteralCoordinatesForEveryBinOfLengthsOneThroughSixteen()
    {
        for (int length = 1; length <= 16; length++)
        {
            int[] expectedSigned = ExpectedSignedIndices(length);
            for (int index = 0; index < length; index++)
            {
                FourierBinCoordinate coordinate = _utility.Resolve(index, length);

                Assert.Equal(index, coordinate.Index);
                Assert.Equal(expectedSigned[index], coordinate.SignedIndex);
                Assert.Equal(expectedSigned[index] / (double)length, coordinate.CyclesPerSample);
                Assert.Equal(index == 0, coordinate.IsDc);
                Assert.Equal(length % 2 == 0 && index == length / 2, coordinate.IsNyquist);
                Assert.Equal((length - index) % length, coordinate.ConjugatePartnerIndex);
            }
        }
    }

    [Fact]
    public void SignedIndex_MatchesLiteralTablesForPrimeCompositeAndPowerOfTwoLengths()
    {
        foreach (int length in new int[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 })
        {
            int[] expected = ExpectedSignedIndices(length);
            for (int index = 0; index < length; index++)
            {
                Assert.Equal(expected[index], _utility.SignedIndex(index, length));
            }
        }
    }

    [Fact]
    public void SignedIndex_ThrowsForLengthBelowOne()
    {
        ArgumentOutOfRangeException zero = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.SignedIndex(0, 0));
        AssertRejectedArgument(zero, "length");

        ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.SignedIndex(0, -1));
        AssertRejectedArgument(negative, "length");
    }

    [Fact]
    public void SignedIndex_ThrowsForIndexOutsideTheOriginalRange()
    {
        ArgumentOutOfRangeException low = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.SignedIndex(-1, 8));
        AssertRejectedArgument(low, "index");

        ArgumentOutOfRangeException high = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.SignedIndex(8, 8));
        AssertRejectedArgument(high, "index");
    }

    [Fact]
    public void SignedIndex_ThrowsForLengthAboveTheSupportedTransformLimit()
    {
        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(
            () => _utility.SignedIndex(0, FourierTransform.MaxSupportedTransformLength + 1));
        AssertRejectedArgument(error, "length");
    }

    [Fact]
    public void SignedIndices_AreUniqueAndCoverTheSignedRange()
    {
        for (int length = 1; length <= 16; length++)
        {
            bool[] seen = new bool[length];
            for (int index = 0; index < length; index++)
            {
                int signed = _utility.SignedIndex(index, length);
                Assert.InRange(signed, -(length / 2), (length - 1) / 2);
                int slot = signed + (length / 2);
                Assert.False(seen[slot], $"length {length}: signed index {signed} is duplicated");
                seen[slot] = true;
            }

            int occupied = 0;
            for (int slot = 0; slot < length; slot++)
            {
                if (seen[slot])
                {
                    occupied++;
                }
            }

            Assert.Equal(length, occupied);
            Assert.True(seen[0], $"length {length}: the signed index -{length / 2} must be present");
            Assert.True(seen[length - 1], $"length {length}: the signed index {(length - 1) / 2} must be present");
        }
    }

    [Fact]
    public void ConjugatePartner_MatchesLiteralTablesAndIsAnInvolution()
    {
        for (int length = 1; length <= 8; length++)
        {
            int[] expected = ExpectedConjugatePartners(length);
            for (int index = 0; index < length; index++)
            {
                int partner = _utility.ConjugatePartnerIndex(index, length);
                Assert.Equal(expected[index], partner);
                Assert.InRange(partner, 0, length - 1);
                Assert.Equal(index, _utility.ConjugatePartnerIndex(partner, length));
            }
        }
    }

    [Fact]
    public void ConjugatePartner_ThrowsForInvalidArguments()
    {
        ArgumentOutOfRangeException low = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.ConjugatePartnerIndex(-1, 6));
        AssertRejectedArgument(low, "index");

        ArgumentOutOfRangeException high = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.ConjugatePartnerIndex(6, 6));
        AssertRejectedArgument(high, "index");
    }

    [Fact]
    public void DcIsIndexZeroForEverySupportedLength()
    {
        foreach (int length in new int[] { 1, 2, 3, 7, 8, 1023, 1024 })
        {
            Assert.True(_utility.IsDcIndex(0, length));
            if (length > 1)
            {
                Assert.False(_utility.IsDcIndex(1, length));
                Assert.False(_utility.IsDcIndex(length - 1, length));
            }

            Assert.Equal(0, _utility.SignedIndex(0, length));
            Assert.Equal(0, _utility.ConjugatePartnerIndex(0, length));
        }
    }

    [Fact]
    public void NyquistExistsOnlyForEvenLengthsAtSignedMinusHalfLength()
    {
        for (int length = 1; length <= 16; length++)
        {
            if (length % 2 == 0)
            {
                int nyquist = length / 2;
                Assert.True(_utility.IsNyquistIndex(nyquist, length));
                Assert.Equal(-(length / 2), _utility.SignedIndex(nyquist, length));
                Assert.Equal(nyquist, _utility.ConjugatePartnerIndex(nyquist, length));
                for (int index = 0; index < length; index++)
                {
                    if (index != nyquist)
                    {
                        Assert.False(_utility.IsNyquistIndex(index, length));
                    }
                }
            }
            else
            {
                for (int index = 0; index < length; index++)
                {
                    Assert.False(_utility.IsNyquistIndex(index, length));
                }
            }
        }
    }

    [Fact]
    public void DcAndEvenLengthNyquistAreSelfPaired()
    {
        foreach (int length in new int[] { 2, 4, 6, 8, 16, 1024 })
        {
            Assert.Equal(0, _utility.ConjugatePartnerIndex(0, length));
            Assert.Equal(length / 2, _utility.ConjugatePartnerIndex(length / 2, length));
        }
    }

    [Fact]
    public void NonSelfPairedPartnersHaveOppositeSignedIndices()
    {
        for (int length = 1; length <= 16; length++)
        {
            for (int index = 0; index < length; index++)
            {
                int partner = _utility.ConjugatePartnerIndex(index, length);
                int signed = _utility.SignedIndex(index, length);
                int partnerSigned = _utility.SignedIndex(partner, length);
                if (partner == index)
                {
                    if (index == 0)
                    {
                        Assert.Equal(0, signed);
                    }
                    else
                    {
                        Assert.Equal(-(length / 2), signed);
                    }
                }
                else
                {
                    Assert.Equal(-signed, partnerSigned);
                    Assert.NotEqual(0, signed);
                }
            }
        }
    }

    [Fact]
    public void CyclesPerSampleEqualsSignedIndexDividedByLength()
    {
        foreach (int length in new int[] { 1, 2, 3, 5, 6, 7, 8, 10, 12, 13 })
        {
            for (int index = 0; index < length; index++)
            {
                FourierBinCoordinate coordinate = _utility.Resolve(index, length);
                Assert.Equal(coordinate.SignedIndex / (double)length, coordinate.CyclesPerSample);
                Assert.InRange(coordinate.CyclesPerSample, -0.5, 0.5);
                Assert.NotEqual(0.5, coordinate.CyclesPerSample);
            }
        }
    }

    [Fact]
    public void Resolve_ThrowsForInvalidLengthAndOutOfRangeIndex()
    {
        ArgumentOutOfRangeException lengthError = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.Resolve(0, 0));
        AssertRejectedArgument(lengthError, "length");

        ArgumentOutOfRangeException indexError = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.Resolve(4, 4));
        AssertRejectedArgument(indexError, "index");
    }

    [Fact]
    public void ShiftCoordinateUtilities_MatchLiteralPermutationTables()
    {
        for (int length = 1; length <= 12; length++)
        {
            int[] shiftSources = ExpectedShiftSourceIndices(length);
            int[] inverseSources = ExpectedInverseShiftSourceIndices(length);
            for (int position = 0; position < length; position++)
            {
                Assert.Equal(shiftSources[position], _utility.OriginalIndexAtShiftedPosition(position, length));
                Assert.Equal(inverseSources[position], _utility.ShiftedPositionOfOriginalIndex(position, length));
            }
        }
    }

    [Fact]
    public void ShiftCoordinateUtilities_AreMutualInversesInBothDirections()
    {
        for (int length = 1; length <= 12; length++)
        {
            for (int position = 0; position < length; position++)
            {
                int source = _utility.OriginalIndexAtShiftedPosition(position, length);
                Assert.InRange(source, 0, length - 1);
                Assert.Equal(position, _utility.ShiftedPositionOfOriginalIndex(source, length));

                int inverseSource = _utility.ShiftedPositionOfOriginalIndex(position, length);
                Assert.InRange(inverseSource, 0, length - 1);
                Assert.Equal(position, _utility.OriginalIndexAtShiftedPosition(inverseSource, length));
            }
        }
    }

    [Fact]
    public void ShiftCoordinateUtilities_ThrowForInvalidArguments()
    {
        ArgumentOutOfRangeException low = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.OriginalIndexAtShiftedPosition(-1, 8));
        AssertRejectedArgument(low, "index");

        ArgumentOutOfRangeException high = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.ShiftedPositionOfOriginalIndex(8, 8));
        AssertRejectedArgument(high, "index");

        ArgumentOutOfRangeException lengthError = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.ShiftedPositionOfOriginalIndex(0, 0));
        AssertRejectedArgument(lengthError, "length");
    }

    [Fact]
    public void CoordinateUtilities_AgreeWithResolveAcrossEveryBin()
    {
        foreach (int length in new int[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 })
        {
            for (int index = 0; index < length; index++)
            {
                FourierBinCoordinate coordinate = _utility.Resolve(index, length);
                Assert.Equal(coordinate.SignedIndex, _utility.SignedIndex(index, length));
                Assert.Equal(coordinate.ConjugatePartnerIndex, _utility.ConjugatePartnerIndex(index, length));
                Assert.Equal(coordinate.IsDc, _utility.IsDcIndex(index, length));
                Assert.Equal(coordinate.IsNyquist, _utility.IsNyquistIndex(index, length));
            }
        }
    }

    [Fact]
    public void SupportedLengthBoundaries_ResolveWithoutLargeAllocations()
    {
        const int maximum = FourierTransform.MaxSupportedTransformLength;
        foreach (int length in new int[] { maximum, maximum - 1, (maximum / 2) + 1, maximum / 2 })
        {
            int lastPositive = (length - 1) / 2;
            int firstNegative = lastPositive + 1;

            Assert.Equal(0, _utility.SignedIndex(0, length));
            Assert.Equal(-1, _utility.SignedIndex(length - 1, length));
            Assert.Equal(lastPositive, _utility.SignedIndex(lastPositive, length));
            Assert.Equal(-(length / 2), _utility.SignedIndex(firstNegative, length));
            Assert.Equal(0, _utility.ConjugatePartnerIndex(0, length));
            Assert.Equal(1, _utility.ConjugatePartnerIndex(length - 1, length));
            Assert.Equal(length % 2 == 0, _utility.IsNyquistIndex(length / 2, length));

            FourierBinCoordinate last = _utility.Resolve(length - 1, length);
            Assert.Equal(-1d / length, last.CyclesPerSample);
        }
    }

    [Fact]
    public void LengthAboveTheSupportedLimit_IsRejected()
    {
        const int maximum = FourierTransform.MaxSupportedTransformLength;
        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => _utility.Resolve(0, maximum + 1));
        AssertRejectedArgument(error, "length");
    }

    [Fact]
    public void BinCoordinateDescriptor_IsTheApprovedUtilityDescriptor()
    {
        AlgorithmDescriptor descriptor = _utility.BinCoordinateAlgorithmDescriptor;
        Assert.Equal("fourier.bin-coordinate", descriptor.Id);
        Assert.Equal(new Version(1, 0, 0), descriptor.Version);
        Assert.Equal(AlgorithmCapability.Utility, descriptor.Capability);
        Assert.Equal("none", descriptor.RequiredSamplingAssumption);
        Assert.Equal("1", descriptor.OptionsSchemaVersion);
        Assert.Equal("1", descriptor.OutputSchemaVersion);
    }

    [Fact]
    public void FrequencyAxisDescriptor_RequiresAUniformSampleInterval()
    {
        AlgorithmDescriptor axis = _utility.FrequencyAxisAlgorithmDescriptor;
        Assert.Equal("fourier.frequency-axis", axis.Id);
        Assert.Equal(new Version(1, 0, 0), axis.Version);
        Assert.Equal(AlgorithmCapability.Utility, axis.Capability);
        Assert.Equal("uniform-sample-interval", axis.RequiredSamplingAssumption);
        Assert.Equal("1", axis.OptionsSchemaVersion);
        Assert.Equal("1", axis.OutputSchemaVersion);
    }

    private static void AssertRejectedArgument(ArgumentOutOfRangeException error, string argument)
    {
        Assert.Contains("(Parameter '" + argument + "')", error.Message);
    }
}
