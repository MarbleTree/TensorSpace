namespace TensorSpace.SignalProcessing.FourierTransforms;

// F45: constant-time, allocation-free planning record for the T6.2 frequency utilities. The figures are
// engineering work units and operation-owned allocation bytes for the documented inventory of each
// operation; they are not instruction counts, and they are not measured peak-live or cumulative process
// memory. Callers validate the length before asking for a plan.
internal struct FourierFrequencyPlan
{
    private long _workUnits;
    private long _memoryBytes;

    internal long WorkUnits { get => _workUnits; }

    internal long MemoryBytes { get => _memoryBytes; }

    internal FourierFrequencyPlan(long workUnits, long memoryBytes)
    {
        _workUnits = workUnits;
        _memoryBytes = memoryBytes;
    }

    // Frequency-axis inventory: seven units per bin (checkpoint, signed-coordinate calculation, signed-index
    // store, normalized-frequency division, normalized-frequency store, physical multiply plus finiteness
    // check, physical store), nineteen constant-time units (context check, length lower bound, length upper
    // bound, sampling-interval check, unit null/empty check, stopwatch start, initial checkpoint, plan
    // creation, work comparison, memory comparison, unit-scan entry, T1 resolution calculation, resolution
    // check, three builder allocations, result construction, NumericResult construction, publication
    // checkpoint) and one unit per supplied sampling-unit character for the whitespace scan. Memory is one
    // signed index (4 bytes) plus two coordinates (8 bytes each) per bin, plus 1024 bytes of fixed overhead.
    internal static FourierFrequencyPlan CreateFrequencyAxis(int length, int samplingUnitCharacters)
    {
        long workUnits = checked(checked(7L * (long)length) + checked(19L + (long)samplingUnitCharacters));
        long memoryBytes = checked(checked(20L * (long)length) + 1024L);

        return new FourierFrequencyPlan(workUnits, memoryBytes);
    }

    // Coefficient-permutation inventory: six units per coefficient (checkpoint, source-index mapping, element
    // read, real finiteness check, imaginary finiteness check, element store) plus thirteen constant-time
    // units (context check, empty-input check, supported-length check, stopwatch start, initial checkpoint,
    // plan creation, work comparison, memory comparison, shift-amount computation, builder allocation,
    // result construction, NumericResult construction, publication checkpoint). Memory is one 16-byte
    // coefficient per bin plus 512 bytes of fixed overhead.
    internal static FourierFrequencyPlan CreateCoefficientPermutation(int length)
    {
        long workUnits = checked(checked(6L * (long)length) + 13L);
        long memoryBytes = checked(checked(16L * (long)length) + 512L);

        return new FourierFrequencyPlan(workUnits, memoryBytes);
    }
}
