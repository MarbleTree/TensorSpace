namespace TensorSpace.SignalProcessing.FourierTransforms;

// Constant-time, allocation-free planning record for one transform length. It carries the backend path,
// the internal transform length and the checked work and memory estimates used by FourierTransform.
internal enum FourierPlanStatus
{
    Eligible = 0,
    ExceedsSupportedLength = 1,
    ExceedsVendorInternalLength = 2,
    ExceedsIntegerLength = 3,
};

internal struct FourierTransformPlan
{
    private FourierPlanStatus _status;
    private FourierBackendPath _backendPath;
    private int _internalTransformLength;
    private long _requiredInternalLength;
    private long _workUnits;
    private long _memoryBytes;

    internal FourierPlanStatus Status { get => _status; }

    internal FourierBackendPath BackendPath { get => _backendPath; }

    internal int InternalTransformLength { get => _internalTransformLength; }

    internal long RequiredInternalLength { get => _requiredInternalLength; }

    internal long WorkUnits { get => _workUnits; }

    internal long MemoryBytes { get => _memoryBytes; }

    internal FourierTransformPlan(
        FourierPlanStatus status,
        FourierBackendPath backendPath,
        int internalTransformLength,
        long requiredInternalLength,
        long workUnits,
        long memoryBytes)
    {
        _status = status;
        _backendPath = backendPath;
        _internalTransformLength = internalTransformLength;
        _requiredInternalLength = requiredInternalLength;
        _workUnits = workUnits;
        _memoryBytes = memoryBytes;
    }

    internal const long MaxBluesteinInternalLength = 1L << 30;

    private const int ComplexBytes = 16;
    private const long FixedOverheadBytes = 1024L;

    internal static FourierTransformPlan Create(int length)
    {
        if (length < 1 || length > FourierTransform.MaxSupportedTransformLength)
        {
            return new FourierTransformPlan(
                FourierPlanStatus.ExceedsSupportedLength,
                FourierBackendPath.Radix2,
                0,
                (long)length,
                0L,
                0L);
        }

        FourierBackendPath backendPath = IsPowerOfTwo(length) ? FourierBackendPath.Radix2 : FourierBackendPath.Bluestein;
        long requiredInternalLength = (long)length;
        long internalTransformLength;

        if (backendPath == FourierBackendPath.Radix2)
        {
            internalTransformLength = (long)length;
        }
        else
        {
            requiredInternalLength = checked((2L * (long)length) - 1L);
            if (requiredInternalLength > MaxBluesteinInternalLength)
            {
                return new FourierTransformPlan(
                    FourierPlanStatus.ExceedsVendorInternalLength,
                    FourierBackendPath.Bluestein,
                    0,
                    requiredInternalLength,
                    0L,
                    0L);
            }

            internalTransformLength = PowerOfTwoAtOrAbove(requiredInternalLength);
        }

        if (internalTransformLength > int.MaxValue)
        {
            return new FourierTransformPlan(
                FourierPlanStatus.ExceedsIntegerLength,
                backendPath,
                0,
                internalTransformLength,
                0L,
                0L);
        }

        int levels = CeilingLog2(internalTransformLength);
        long workUnits = backendPath == FourierBackendPath.Radix2
            ? checked((long)length * ((long)levels + 6L))
            : checked(
                checked(3L * internalTransformLength * ((long)levels + 1L))
                + checked(7L * (long)length)
                + checked(3L * internalTransformLength)
                + 4L);
        long memoryBytes = backendPath == FourierBackendPath.Radix2
            ? checked((long)ComplexBytes * 2L * (long)length) + FixedOverheadBytes
            : checked(
                checked((long)ComplexBytes * 3L * (long)length)
                + checked((long)ComplexBytes * 2L * internalTransformLength)
                + FixedOverheadBytes);

        return new FourierTransformPlan(
            FourierPlanStatus.Eligible,
            backendPath,
            (int)internalTransformLength,
            requiredInternalLength,
            workUnits,
            memoryBytes);
    }

    private static bool IsPowerOfTwo(long value)
    {
        return value > 0L && (value & (value - 1L)) == 0L;
    }

    private static long PowerOfTwoAtOrAbove(long value)
    {
        return value <= 1L ? 1L : 1L << CeilingLog2(value);
    }

    private static int CeilingLog2(long value)
    {
        if (value <= 1L)
        {
            return 0;
        }

        long remaining = value - 1L;
        int log = 0;
        while (remaining != 0L)
        {
            remaining >>>= 1;
            log++;
        }

        return log;
    }
}
