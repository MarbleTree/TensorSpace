using System.Numerics;
using MathNet.Numerics.Providers.FourierTransform;

namespace TensorSpace.SignalProcessing.FourierTransforms;

internal sealed class FourierBackendAdapter
{
    private readonly Func<Complex[], Complex[]> _forward;
    private readonly Func<Complex[], Complex[]> _inverse;

    public FourierBackendAdapter(Func<Complex[], Complex[]> forward, Func<Complex[], Complex[]> inverse)
    {
        ArgumentNullException.ThrowIfNull(forward);
        ArgumentNullException.ThrowIfNull(inverse);

        _forward = forward;
        _inverse = inverse;
    }

    internal static FourierBackendAdapter DefaultAdapter()
    {
        ManagedFourierTransformProvider provider = new ManagedFourierTransformProvider();

        return new FourierBackendAdapter(
            work =>
            {
                provider.Forward(work, FourierTransformScaling.NoScaling);
                return work;
            },
            work =>
            {
                provider.Backward(work, FourierTransformScaling.NoScaling);
                return work;
            });
    }

    internal void RunForward(Complex[] work)
    {
        CopyInto(work, _forward(work));
    }

    internal void RunInverse(Complex[] work)
    {
        CopyInto(work, _inverse(work));
    }

    private static void CopyInto(Complex[] destination, Complex[]? source)
    {
        if (source is null || source.Length != destination.Length)
        {
            throw new InvalidOperationException("The backend adapter must return one coefficient per working-array element.");
        }

        if (source == destination)
        {
            return;
        }

        for (int index = 0; index < destination.Length; index++)
        {
            destination[index] = source[index];
        }
    }
}
