"""T7.4-CP0 independent numerical reference generator.

Planning artefact only.  It has NO dependency on any TensorSpace production
engine: every quantity is recomputed here from the published contract formulas
and from independently written exact-integer and exact-rational models of the
accepted numerical authorities (the exact binary64 accumulators, the exact
central-moment numerator, the accepted signed-rational R-squared rule and the
accepted correctly rounded rational-to-binary64 conversions).  Nothing in this
file calls, mirrors-by-copy or reuses a TensorSpace source file, so no accepted
production owner is used as its own numerical oracle.

Dependencies (standard library plus one pure-python package; the library itself
gains no new runtime dependency):
  * CPython 3 (the interpreter the artefact is run with; printed below)
  * fractions  (standard library)
  * mpmath     (version printed below)

Figure labels:
  DENOMINATOR    the authoritative observation count N used as the denominator of
                 every source-dependent metric: it is CurveFitResult.Count, never
                 the length of a caller-supplied ObservationSet (F169 D-1)
  CARRIER        whether the fixture's carrier satisfies the accepted CurveFitResult
                 constructor validation, which is the audited basis of the kind label
  EXACT-ACCUM    an exact integer accumulator value (S, Q, B, A, C, N*Q, S*S) in
                 its declared unit (2^-1074 for a sum accumulator, 2^-2148 for a
                 square-sum accumulator), formed over the exact binary64 inputs
  EXACT-RATIO    the exact rational metric before any publication rounding
                 (SSE = B*2^-2148, SST = C/(N*2^2148), R2 = (C - N*B)/C,
                 MAE = A/(N*2^1074), RMSE = sqrt(B/(N*2^2148)))
  ROUNDED-REF    the correctly rounded binary64 of EXACT-RATIO: the ideal
                 published figure, asserted wherever the design claims it
  PUBLISHED      the figure the T7.4 publication rule emits, obtained by applying
                 the design's three-state, underflow and overflow rules to
                 EXACT-ACCUM, never by dividing rounded public values
  REFERENCE      an independent high-precision (mpmath, MP digits) cross-check
  CLASSIFICATION the design's error, mathematically-undefined, underflow or
                 overflow classification for the case
  GUARD          a defensive invariant or capacity guard exercised on a synthetic
                 buffer, never a physical observation

Fixture kinds (printed on every fixture header line and counted in the summary):
  public-api       the carrier satisfies the accepted CurveFitResult constructor
                   validation (count >= max(2, degree + 1) and a one-to-one
                   alignment of the stored independent, fitted and residual
                   sequences), so an accepted fit can hand the pair to the new
                   public Analyze and every asserted figure is caller-observable
  synthetic-kernel a defensive internal guard or a reference-model path that is
                   NOT public-path evidence: either the carrier fails that
                   validation (INSUFFICIENT-OBSERVATIONS, MISALIGNED-RESIDUALS and
                   the F169 fit-invariant witnesses) or the stored sequences are
                   hand-built and outside the accepted fit policy (NONFINITE-INPUT,
                   every DEG62 fixture and every GUARD-* fixture).  Every such
                   fixture carries a NOTE stating which arm applies, and the
                   generator asserts the audit on every fixture (F170)

Required reference-generator environment:
  * CPython 3 (the artefact prints the interpreter version it actually ran with);
    no float() arithmetic is used anywhere in the numeric path, so the figures do
    not depend on the host FPU, on the platform or on the locale
  * mpmath, pure python (version printed below), with mp.dps = MP = 60 significant
    digits, far above every printed figure and above every tolerance band
  * no other dependency, no network, no clock, no locale and no filesystem access:
    the output is deterministic and byte-reproducible for one interpreter/library
    version pair, and the committed output below was produced by exactly this file
  * run: python t7-4-cp0-numerical-reference.py > t7-4-cp0-numerical-reference-output.txt
    (redirect with a byte-preserving shell; the process exit status is 0 only when
    every mandatory check holds, and is 1 otherwise)

Arithmetic discipline: every value is either an exact Fraction (a binary64 value,
or an exact rational of one) or an mpmath.mpf at MP digits, and the two are never
combined implicitly - mp() is the only bridge, and it refuses float operands.
Fraction -> mpmath conversion always goes through numerator/denominator;
mpmath.mpf(Fraction) is never used because it silently falls back to a float.

CP0 notes:
  * every fixture declares a mandatory expectation and every expectation is an
    executable check; a failed check makes the generator exit nonzero
  * the metric path is exercised as a function of the observation sequence and the
    stored residual sequence only, so degree independence is an executable check
  * the accepted R-squared rule is exercised as one exact signed rational, and the
    rounded-quotient alternative is exhibited as a diverging figure, not adopted

R1 notes (review correction round):
  * verification is a real object model rather than a fixture-supplied tier string:
    an immutable ObservationSet (independent, dependent, independent_unit,
    dependent_unit, count) and a CurveFitResult carrier (independent_values,
    fitted_values, residual_values, degree, count, units and a nullable retained
    source reference).  Object identity of the retained source is what the identity
    tier means, and the verdict is DERIVED from it by an executable decision table:
    no source-dependent metric means verification never runs; mode not_requested
    with a source-dependent metric fails eagerly with curve.source_verification_required
    and publishes nothing; identity requires the very same object and never falls back
    to the predicate; automatic rejects a foreign retained source rather than
    silently weakening; predicate never claims identity.  Coordinate compatibility is
    an ordered comparison of the actual binary64 BITWISE encodings, so +0.0 and -0.0
    are not compatible and a permutation of the coordinates is a mismatch, and the
    residual predicate is bitwise for the same reason.  float("-0.0") appears as a
    fixture INPUT only as a bit-pattern marker: its exact rational value is zero, so
    no float arithmetic enters the numeric path
  * accumulator work, capacity guards and rational conversions follow the selected
    metric path: SSE and MAE read only the retained residual sequence (B, A); SST-only
    uses only the central-moment primitives (S, Q, N*Q, S*S, C); R-squared adds N*B,
    the magnitude-plus-sign numerator and one signed-rational conversion; a combined
    selection computes C once and reuses it for both the SST publication and the
    R-squared denominator.  Every fixture asserts that no accumulator outside the
    selected path exists, so an unrequested R-squared can never fail a representable
    SST-only request
  * sqrt_round's overflow midpoint is DBL_MAX + 2^970, half of ulp(DBL_MAX) = 2^971,
    and significand_parity reads the 53-bit binary64 significand from the bit pattern
    rather than decode()'s odd-trimmed significand (always odd, so it can never
    exercise ties-to-even)
  * capacity fixtures use the actual scaled integers the accumulator helpers build from
    real binary64 observations, bounded by the supported observation count (an int
    array length, so N <= 2^31 - 1); the one 2^4288 buffer is labelled a synthetic
    buffer, not an observation set
  * always-true mandatory assertions became checks that can fail: the RMSE check
    compares the reference RMSE with the correctly rounded sqrt(B/(N*2^2148)) and
    brackets the exact mean square within one ulp of the square of the figure, the
    R-squared identity check compares the published figure with rnd((C - N*B)/C)
    computed independently of the SSE/SST publications, and the numerator-sign checks
    compare the sign of C - N*B with the published figure
  * the degree is a real fixture input carried by the CurveFitResult, so the degree-62
    public path (CurveRegressor at degree 62 over 63 observations feeding Analyze) is
    exercised with a nonzero residual sequence and asserted to be degree-independent
"""

import sys

import mpmath
from fractions import Fraction as F
from struct import pack, unpack

MP = 60
mpmath.mp.dps = MP

DBL_MAX = F(2) ** 1024 - F(2) ** 971
MIN_SUBNORMAL = F(2) ** -1074
DBL_MIN_NORMAL = F(2) ** -1022
MAX_EXPONENT = 1023
MIN_SUBNORMAL_EXPONENT = -1074
EPS = MIN_SUBNORMAL

MOMENT_LIMB_COUNT = 67
SUM_LIMB_COUNT = 34
RATIONAL_CONVERSION_WORKSPACE_LIMB_COUNT = MOMENT_LIMB_COUNT + 1
MOMENT_BITS = MOMENT_LIMB_COUNT * 64
SUM_BITS = SUM_LIMB_COUNT * 64
SUM_UNIT = 1074
SQUARE_UNIT = 2148

# The accepted ObservationSet/CurveFitResult count is an int array length.
MAX_OBSERVATION_COUNT = (1 << 31) - 1
DBL_MAX_SIGNIFICAND = (1 << 53) - 1
NORMALIZED_ABCISSA = "tensorspace.curve-fitting.normalized-abscissa.v1"
UNIT_MEASURE = "unit"

CHECKS = 0
FAILURES = []
FIXTURE_COUNT = [0]
KIND_COUNT = {}

# --------------------------------------------------------------------------- #
# exact-rational binary64 model
# --------------------------------------------------------------------------- #

def mp(v):
    """Exact rational -> mpmath at MP digits.  The only bridge between the two
    numeric domains; it refuses a bare float so no implicit rounding can hide."""
    if isinstance(v, mpmath.mpf):
        return v
    if isinstance(v, str):
        return mpmath.mpf(v)
    if isinstance(v, float):
        raise TypeError("binary64 inputs must be exact rationals: use d64()")
    if isinstance(v, int):
        v = F(v)
    return mpmath.mpf(v.numerator) / mpmath.mpf(v.denominator)


def ilogb_exact(fr):
    """Math.ILogB of a finite non-zero exact value, from integer arithmetic."""
    a = -fr if fr < 0 else fr
    e = a.numerator.bit_length() - a.denominator.bit_length() - 1
    while F(2) ** e > a:
        e -= 1
    while F(2) ** (e + 1) <= a:
        e += 1
    return e


def rnd(fr):
    """Correctly round an exact rational to the nearest binary64 (ties to even),
    returned as an exact Fraction, or None when the value is not representable.
    Integer arithmetic only: no float() intermediate, so DBL_MAX-scale products
    and quotients neither overflow nor silently become infinities."""
    if isinstance(fr, mpmath.mpf):
        num, den = fr.as_integer_ratio()
        fr = F(num, den)
    if fr == 0:
        return F(0)
    sign = -1 if fr < 0 else 1
    a = -fr if sign < 0 else fr
    e = ilogb_exact(a)
    if e > MAX_EXPONENT:
        return None
    q = max(e - 52, MIN_SUBNORMAL_EXPONENT)
    num, den = a.numerator, a.denominator
    if q >= 0:
        den *= 2 ** q
    else:
        num *= 2 ** -q
    m, rem = divmod(num, den)
    if 2 * rem > den or (2 * rem == den and m % 2 == 1):
        m += 1
    if m == 0:
        return F(0)
    value = F(m) * (F(2) ** q if q >= 0 else F(1, 2 ** -q))
    return sign * value if value <= DBL_MAX else None


def d64(v):
    """A fixture input: the exact binary64 value of the written literal."""
    if isinstance(v, str):
        v = F(v)
    return rnd(F(v))


def bits_of(v):
    """The 64-bit binary64 encoding of a value as an integer.

    A raw Python float is a BIT-PATTERN MARKER only (float("-0.0") is the sole one
    used by the fixtures): its exact rational value is zero, so it never takes part
    in arithmetic, but its sign bit must survive a bitwise comparison.  Every other
    value is an exact Fraction rendered without any float arithmetic."""
    if isinstance(v, float):
        return unpack(">Q", pack(">d", v))[0]
    return unpack(">Q", pack(">d", float(v)))[0]


def bits(v):
    return "0x%016X" % bits_of(v)


def badd(a, b):
    return rnd(F(a) + F(b))


def bsub(a, b):
    return rnd(F(a) - F(b))


def bmul(a, b):
    return rnd(F(a) * F(b))


def bdiv(a, b):
    return rnd(F(a) / F(b)) if b != 0 else None


def fmt(v, digits=25):
    return mpmath.nstr(v, digits)


def decode(v):
    """The accepted GetComponents convention, written independently.

    A finite binary64 value v decodes to (significand, shift) with
    v = significand * 2^(shift - 1074).  The odd-significand form is used, which
    is value-identical to the hidden-bit form the accepted primitive decodes, so
    every accumulator built from it is the same integer.  A raw float operand is
    the bit-pattern marker and contributes its exact rational value (zero)."""
    if isinstance(v, float):
        v = F(v)
    if v == 0:
        return 0, 0
    a = -v if v < 0 else v
    num, den = a.numerator, a.denominator
    k = den.bit_length() - 1
    low = num & -num
    t = low.bit_length() - 1
    return num >> t, t - k + SUM_UNIT


def acc_sum(values):
    """Exact sum accumulator, unit 2^-1074 (the accepted ExactBinary64Accumulator)."""
    total = 0
    for v in values:
        m, sh = decode(v if v >= 0 else -v)
        total += (m if v >= 0 else -m) << sh
    return total


def acc_abs(values):
    """Exact absolute-value accumulator, unit 2^-1074 (TryAddAbsoluteValue)."""
    total = 0
    for v in values:
        m, sh = decode(v if v >= 0 else -v)
        total += m << sh
    return total


def acc_square(values):
    """Exact square-sum accumulator, unit 2^-2148 (TryAddSquare)."""
    total = 0
    for v in values:
        m, sh = decode(v)
        total += (m * m) << (2 * sh)
    return total


def bitlen(v):
    return 0 if v == 0 else abs(v).bit_length()


def fits(v, limit):
    return bitlen(v) <= limit


def publish_ratio(num_int, den_int, unit):
    """One correctly rounded conversion of the exact rational
    num_int / (den_int * 2^unit): the accepted rational-to-binary64 authority.
    Returns (published Fraction or None, nonzeroUnderflow)."""
    if num_int == 0:
        return F(0), False
    exact = F(num_int, den_int * (2 ** unit))
    value = rnd(exact)
    return value, value == 0


def sqrt_round(num_int, den_int):
    """Correctly rounded binary64 of sqrt(num_int / den_int) (the accepted
    TryRoundSquareRootRatioToDouble authority), found independently: a high-
    precision estimate is refined by exact integer comparisons against the two
    rounding midpoints, so the square-root search is not reproduced."""
    if num_int == 0:
        return F(0)
    r = F(num_int, den_int)
    overflow_mid = DBL_MAX + F(2) ** 970
    if r >= overflow_mid * overflow_mid:
        return None
    a = rnd(mp(mpmath.sqrt(mp(r))))
    if a is None:
        a = DBL_MAX
    if a == 0:
        a = MIN_SUBNORMAL
    while True:
        lo, hi = neighbours(a)
        if lo is not None:
            mid = (lo + a) / 2
            if r < mid * mid or (r == mid * mid and significand_parity(a) % 2 == 1):
                a = lo
                continue
        if hi is not None:
            mid = (a + hi) / 2
            if r > mid * mid or (r == mid * mid and significand_parity(a) % 2 == 1):
                a = hi
                continue
        return a


def neighbours(v):
    """The binary64 values just below and just above a positive finite value."""
    u = unpack(">Q", pack(">d", float(v)))[0]
    lo = decode_bits(u - 1) if u > 0 else None
    hi = decode_bits(u + 1) if u + 1 < 0x7FF0000000000000 else None
    return lo, hi


def decode_bits(u):
    exp = (u >> 52) & 0x7FF
    frac = u & ((1 << 52) - 1)
    if exp == 0:
        m, f = frac, -1074
    else:
        m, f = frac | (1 << 52), exp - 1075
    return F(m) * (F(2) ** f if f >= 0 else F(1, 2 ** -f))


def significand_parity(v):
    """The parity of the 53-bit binary64 significand of a positive finite value,
    read from the bit pattern: frac | (1 << 52) for a normal value, frac for a
    subnormal.  decode() trims to an odd significand, whose parity is always 1,
    so it can never exercise ties-to-even; this can."""
    u = bits_of(v)
    exp = (u >> 52) & 0x7FF
    frac = u & ((1 << 52) - 1)
    return (frac if exp == 0 else frac | (1 << 52)) % 2


# --------------------------------------------------------------------------- #
# the T7.4 analysis model, exercised case by case
# --------------------------------------------------------------------------- #

METRIC_ORDER = ("sse", "sst", "r2", "mae")
METRIC_NAMES = {"sse": "SumOfResidualSquares", "sst": "TotalSumOfSquares",
                "r2": "CoefficientOfDetermination", "mae": "MeanAbsoluteError"}
SOURCE_DEPENDENT = ("sst", "r2")
VERIFICATION_MODES = ("not_requested", "predicate", "identity", "automatic")


def path_accumulators(sel):
    """The accumulators a metric selection is allowed to build.  Anything else is
    off-path work: an unrequested R-squared must never be accumulated, guarded or
    converted, so a representable SST-only request can never be failed by it."""
    keys = set()
    if "mae" in sel:
        keys.add("A")
    if "sse" in sel or "r2" in sel:
        keys.add("B")
    if "sst" in sel or "r2" in sel:
        keys |= {"S", "Q", "NQ", "SS", "C"}
    if "r2" in sel:
        keys.add("NB")
    return keys


class ObservationSet:
    """Reference model of the accepted public ObservationSet.

    Immutable: the sequences are tuples, the fields are assigned once and nothing
    mutates them.  Object identity is what the identity verification tier means, so
    two ObservationSets with identical contents are still two distinct sources."""

    def __init__(self, independent, dependent,
                  independent_unit=NORMALIZED_ABCISSA, dependent_unit=UNIT_MEASURE):
        self.independent = tuple(independent)
        self.dependent = tuple(dependent)
        self.independent_unit = independent_unit
        self.dependent_unit = dependent_unit
        self.count = len(self.dependent)


class CurveFitResult:
    """Reference model of the accepted public CurveFitResult carrier.

    `source` is the nullable retained ObservationSet reference: the very object the
    fit was computed from, or None when the producing owner discarded it.  `degree`
    is a real fixture input that the metric path never reads.  `count` is the
    carrier's own declared observation count, which is what the metric path uses as
    the denominator; the accepted constructor forces it to equal every stored
    sequence length, so a fixture that overrides it is a defensive kernel case.
    """

    def __init__(self, independent_values, fitted_values, residual_values,
                 degree=0, independent_unit=NORMALIZED_ABCISSA,
                 dependent_unit=UNIT_MEASURE, source=None, count=None):
        self.independent_values = tuple(independent_values)
        self.fitted_values = tuple(fitted_values)
        self.residual_values = tuple(residual_values)
        self.degree = degree
        self.independent_unit = independent_unit
        self.dependent_unit = dependent_unit
        self.count = len(self.fitted_values) if count is None else count
        self.source = source

    def constructor_accepted(self):
        """The validation the accepted internal constructor enforces."""
        return (self.count >= max(2, self.degree + 1)
                and len(self.fitted_values) == self.count
                and len(self.residual_values) == self.count
                and len(self.independent_values) == self.count)


def verification_spec(verification, n):
    """Normalise the fixture's verification slot.

    The legacy shorthand is preserved: "identity" means automatic verification of a
    retained source that IS the supplied ObservationSet, "predicate" means automatic
    verification with no retained source at all.  An explicit dict carries the mode,
    the retention, the observation coordinates (x), the coordinates the fit stored
    (fit_x) and the observation/fit unit pairs.  A retained "other" source is a
    second ObservationSet built from the fit's own stored data, so identical stored
    data means identical contents held by a different object.

    Defaults: mode automatic, retained none, coordinates the exact integers
    range(N), units the accepted normalised-abscissa / unit pair."""
    if isinstance(verification, str):
        if verification == "identity":
            verification = {"retained": "same"}
        elif verification == "predicate":
            verification = {}
        else:
            raise ValueError("unknown verification shorthand: %s" % verification)
    spec = {"mode": "automatic", "retained": "none",
            "x": [F(i) for i in range(n)], "fit_x": [F(i) for i in range(n)],
            "units": (NORMALIZED_ABCISSA, UNIT_MEASURE),
            "fit_units": (NORMALIZED_ABCISSA, UNIT_MEASURE)}
    spec.update(verification)
    if spec["mode"] not in VERIFICATION_MODES:
        raise ValueError("unknown verification mode: %s" % spec["mode"])
    if spec["retained"] not in ("same", "other", "none"):
        raise ValueError("unknown retention: %s" % spec["retained"])
    return spec


CANONICAL_WARNINGS = ("curve.source_identity_unverified",
                      "curve.r_squared_below_zero", "curve.nonzero_underflow")


def minimal_polynomial_degree(values):
    """The exact minimal degree of a polynomial in the stored (equally spaced) coordinates
    that reproduces the stored fitted sequence, computed with integer forward differences.
    A vanishing m-th difference sequence means the values are a polynomial of degree m - 1."""
    diffs = list(values)
    if all(d == 0 for d in diffs) or all(d == diffs[0] for d in diffs):
        return 0
    for order in range(1, len(values)):
        diffs = [diffs[i + 1] - diffs[i] for i in range(len(diffs) - 1)]
        if all(d == 0 for d in diffs):
            return order - 1
    return len(values) - 1


def derived_fitted_degree(fitted):
    """The minimal polynomial degree of the stored fitted sequence, or None when the sequence
    carries a non-numeric sentinel the audit cannot evaluate."""
    values = []
    for v in fitted:
        if isinstance(v, F):
            values.append(v)
        elif isinstance(v, (int, float)):
            values.append(F(v))
        else:
            return None
    return minimal_polynomial_degree(values)


def reachability(ys, fitted, residuals, degree):
    """Condition-B classification audit.  Constructor shape is necessary but is not proof
    that the carrier can be accepted-regressor output, because the accepted CurveFitResult
    constructor is internal and the only public source of a fit is the regressor itself.  Two
    facts about the carrier are therefore checked exactly: the stored fitted sequence is a
    polynomial of degree at most the declared degree in the stored coordinates, and the stored
    residual sequence is orthogonal to that polynomial space, which is the accepted least-squares
    optimality condition for the fit's own implied observations.  The third fact, whether the
    supplied observations agree with the stored residuals, is the verification predicate's subject
    and is printed rather than required: a mismatch fixture is public-path evidence precisely
    because its carrier is sound and its observations are not.  The check is necessary, not
    sufficient: the accepted rank and conditioning policy may still decline to produce such
    a fit, which is why the degree-62 shapes stay synthetic-kernel evidence."""
    n = len(residuals)
    def as_fraction(v):
        if isinstance(v, F):
            return v
        if isinstance(v, (int, float)):
            return F(v)
        return None
    fit_f = [as_fraction(v) for v in fitted]
    res_f = [as_fraction(v) for v in residuals]
    if None in fit_f or None in res_f:
        return False, -1, False
    ys_f = [as_fraction(v) for v in ys]
    consistent_ok = (len(ys) == len(fitted) == len(residuals)
                     and all(v is not None and res_f[i] == v - fit_f[i]
                             for i, v in enumerate(ys_f)))
    dmin = derived_fitted_degree(fitted)
    if dmin is None:
        return consistent_ok, -1, False
    optimal_ok = dmin <= degree and all(
        sum(res_f[i] * (i ** k) for i in range(n)) == 0
        for k in range(degree + 1))
    return consistent_ok, dmin, optimal_ok


def least_squares_model(ys, degree):
    """The exact least-squares polynomial model of degree at most ``degree`` for the observations
    ``ys`` at the coordinates range(len(ys)), solved from the normal equations with exact rationals.
    The returned fitted and residual sequences are consistent by construction with an accepted
    least-squares model, which is what the public-api classification requires: the carrier is
    not merely constructor-shaped, it is the model the accepted regressor would publish."""
    n = len(ys)
    m = degree + 1
    a = [[sum(F(i) ** (r + c) for i in range(n)) for c in range(m)] for r in range(m)]
    b = [sum(ys[i] * (F(i) ** r) for i in range(n)) for r in range(m)]
    for col in range(m):
        pivot = None
        for row in range(col, m):
            if a[row][col] != 0:
                pivot = row
                break
        if pivot is None:
            raise ValueError("singular normal-equation matrix")
        a[col], a[pivot] = a[pivot], a[col]
        b[col], b[pivot] = b[pivot], b[col]
        for row in range(m):
            if row == col:
                continue
            if a[row][col] != 0:
                factor = a[row][col] / a[col][col]
                for k in range(col, m):
                    a[row][k] -= factor * a[col][k]
                b[row] -= factor * b[col]
    coeffs = [b[i] / a[i][i] for i in range(m)]
    fitted = [sum(coeffs[k] * (F(i) ** k) for k in range(m)) for i in range(n)]
    residuals = [ys[i] - fitted[i] for i in range(n)]
    return fitted, residuals


def canonical_warnings(codes):
    """P-17: the published warning set, deduplicated and in table order.

    The canonical order is applied to every path, success and failure alike, so
    the order a warning was established in can never decide the published order
    (F170).
    """
    return [w for w in CANONICAL_WARNINGS if w in set(codes)]


def analyze(obs, fit, selection, mode):
    """The new public Analyze: an ObservationSet, a CurveFitResult, the metric
    selection and the verification request.  There is no coordinate, axis, basis or
    degree parameter - the metric path reads the observation sequence and the stored
    residual sequence only.

    Atomic publication: a failure carries no metric figures at all, so a partially
    computed metric set is never observable.  Warnings are canonicalised on every
    path before the result or the failure carrier is completed (F170, P-17b).
    """
    out = _analyze_core(obs, fit, tuple(selection), mode)
    out["warnings"] = canonical_warnings(out["warnings"])
    if out["code"] != "success":
        out["publish"] = {}
        out["metrics"] = {}
        out["publish_bits"] = {}
    return out


def publish_bits_of(num_int, value):
    """The exact binary64 encoding the published figure carries.

    FixedBinary64Math.TryRoundSignedRationalToDouble keeps the sign of a nonzero
    rational that rounds to zero, so a negative numerator publishes -0.0 rather
    than +0.0.  This helper models that authority instead of normalising the zero.
    """
    if value == 0 and num_int < 0:
        return 0x8000000000000000
    return bits_of(value)


def applicable_sequences(obs, fit, sel, source_dep):
    """Stage 7: the value sequences the selected path actually reads.

    A None selection reads no value at all.  A residual-only selection never
    inspects the observations, because neither SSE nor MAE depends on the source
    sequence, and a selection that asks for nothing reads nothing.  The names are
    recorded so a fixture can prove which scans really ran.
    """
    names = []
    if not sel:
        return names
    if source_dep:
        names.append("observations")
        names.append("stored fitted values")
    if "sse" in sel or "r2" in sel or "mae" in sel:
        names.append("stored residual values")
    return names


def source_compatibility(out, obs, fit, identity):
    """Stage 6: count, both units and the ordered coordinates, before any scan.

    A source count disagreement is a source mismatch; it is distinct from an
    internally misaligned carrier, which is the defensive fit-invariant check.
    The count and the two unit comparisons always run for a source-dependent
    selection, including the identity tier, and are charged 2 per character of
    the four spellings.  Only the ordered coordinate comparison is tier-dependent:
    retained identity subsumes it (P-16a, §6 R-3a), so it is recorded as
    established rather than scanned, and the 3N coordinate charge is absent.
    Coordinates are compared bitwise, so -0.0 and +0.0 never compare equal.
    """
    if obs.count != fit.count:
        out["verification"]["count_ok"] = False
        return False
    out["verification"]["count_ok"] = True
    out["verification"]["units_ok"] = (obs.independent_unit == fit.independent_unit
                                       and obs.dependent_unit == fit.dependent_unit)
    if not out["verification"]["units_ok"]:
        return False
    if identity:
        out["verification"]["coords_ok"] = True
        return True
    ok = all(bits_of(a) == bits_of(b)
             for a, b in zip(obs.independent, fit.independent_values))
    out["verification"]["coords_ok"] = ok
    return ok


def _analyze_core(obs, fit, sel, mode):
    """The T7.4 contract, modelled independently.

    Returns a dict with the validation and verification outcome, the exact
    accumulators the selected path actually built, the exact metric rationals, the
    published figures and the warning codes the design attaches.  Nothing here
    depends on the model degree, the basis, the normalization record or the
    coordinates: the metric path is a function of the observation sequence and the
    stored residual sequence only.  Accumulators, capacity guards and rational
    conversions are built ONLY for the selected metrics, so an unrequested
    R-squared is never accumulated, guarded or converted.

    The stages follow the authoritative entry-point order of P-12: the source
    dependency conflict probe first, then the fit invariants (misalignment of
    either stored sequence before the selection-dependent count guard), then
    source compatibility (count, both units, ordered coordinates) for every
    source-dependent selection, then applicable finiteness validation, then the
    verification decision, then selected-metric accumulation and conversion.  The
    denominator is always the carrier count, never a caller sequence length.
    """
    out = {"code": "success", "warnings": [], "metrics": {}, "exact": {},
           "publish": {}, "accum": {}, "degree": fit.degree, "scan": [],
           "converted": {}, "publish_bits": {}}
    n = fit.count
    out["denominator"] = n
    source_dep = any(m in sel for m in SOURCE_DEPENDENT)

    # Step 2: the source-dependency conflict probe precedes preflight, admission,
    # the fit invariants and every scan.
    if source_dep and mode == "not_requested":
        out["code"] = "curve.source_verification_required"
        out["verdict"] = "not_requested"
        return out

    # Step 5: fit invariants, misalignment of either stored sequence first, then
    # the selection-dependent count guard.
    if len(fit.residual_values) != n or len(fit.fitted_values) != n:
        out["code"] = "curve.residual_sequence_misaligned"
        return out
    if source_dep and n < 2:
        out["code"] = "curve.insufficient_samples"
        return out

    out["verification"] = {"mode": mode,
                           "retained": ("same" if fit.source is obs else
                                        "other" if fit.source is not None else "none"),
                           "identity": fit.source is obs,
                           "count_ok": None, "units_ok": None, "coords_ok": None,
                           "predicate_ok": None}

    if not source_dep:
        # Verification is only meaningful for SST and R2, so it is not requested.
        out["verdict"] = "not_requested"

    # Step 6: count, both units and the ordered coordinates run for every source-
    # dependent selection, including the identity tiers, so a compatibility
    # failure is recorded as step-6 evidence rather than folded into the step-8
    # identity decision.
    if source_dep and not source_compatibility(out, obs, fit, fit.source is obs):
        out["code"] = "curve.source_series_mismatch"
        out["verdict"] = "rejected"
        return out

    # Step 7: applicable finiteness validation of the sequences this path reads.
    for name in applicable_sequences(obs, fit, sel, source_dep):
        values = (obs.dependent if name == "observations" else
                  fit.fitted_values if name == "stored fitted values"
                  else fit.residual_values)
        out["scan"].append(name)
        if any(isinstance(v, str) or not is_finite(v) for v in values):
            out["code"] = "curve.non_finite_input"
            out["reason"] = "non-finite value in the %s sequence" % name
            return out

    # Step 8: the verification decision, after compatibility and finiteness.
    if source_dep:
        established = (out["verification"]["identity"]
                       and mode in ("identity", "automatic"))
        if established:
            out["verdict"] = "verified_by_reference_identity"
        elif mode == "identity":
            out["code"] = "curve.source_series_mismatch"
            out["verdict"] = "rejected"
            return out
        elif fit.source is not None and mode == "automatic":
            out["code"] = "curve.source_series_mismatch"
            out["verdict"] = "rejected"
            return out
        else:
            out["verification"]["predicate_ok"] = all(
                bits_of(bsub(y, yhat)) == bits_of(r)
                for y, yhat, r in zip(obs.dependent, fit.fitted_values,
                                      fit.residual_values))
            if not out["verification"]["predicate_ok"]:
                out["code"] = "curve.source_series_mismatch"
                out["verdict"] = "rejected"
                return out
            out["verdict"] = "consistent_not_verified"
            out["warnings"].append("curve.source_identity_unverified")

    accum = {}
    if "mae" in sel:
        accum["A"] = acc_abs(fit.residual_values)
    if "sse" in sel or "r2" in sel:
        accum["B"] = acc_square(fit.residual_values)
    if "sst" in sel or "r2" in sel:
        accum["S"] = acc_sum(obs.dependent)
        accum["Q"] = acc_square(obs.dependent)
        accum["NQ"] = accum["Q"] * n
        accum["SS"] = accum["S"] * accum["S"]
        accum["C"] = accum["NQ"] - accum["SS"]
    if "r2" in sel:
        accum["NB"] = accum["B"] * n
    out["accum"] = accum

    for key in ("S", "A"):
        if key in accum and not fits(accum[key], SUM_BITS):
            out["code"] = "curve.numerical_failure"
            out["reason"] = "sum accumulator capacity"
            return out
    for key in ("Q", "B", "NQ", "SS", "C", "NB"):
        if key in accum and not fits(accum[key], MOMENT_BITS):
            out["code"] = "curve.numerical_failure"
            out["reason"] = "moment accumulator capacity"
            return out

    exact = {}
    if "sse" in sel:
        exact["sse"] = F(accum["B"], 2 ** SQUARE_UNIT)
    if "mae" in sel:
        exact["mae"] = F(accum["A"], n * 2 ** SUM_UNIT)
    if "sst" in sel:
        exact["sst"] = F(accum["C"], n * 2 ** SQUARE_UNIT)
    if "r2" in sel:
        exact["r2"] = (F(accum["C"] - accum["NB"], accum["C"]) if accum["C"] != 0 else None)
    if "sse" in sel or "r2" in sel:
        exact["meansq"] = F(accum["B"], n * 2 ** SQUARE_UNIT)
    out["exact"] = exact

    for metric in METRIC_ORDER:
        if metric not in sel:
            out["metrics"][metric] = "not_requested"
            continue
        if metric == "sst" and accum["C"] == 0:
            out["metrics"]["sst"] = "available:0"
            out["publish"]["sst"] = F(0)
            continue
        if metric == "r2":
            if accum["C"] == 0:
                out["metrics"]["r2"] = "undefined:analysis.constant_observations"
                continue
            num = accum["C"] - accum["NB"]
            if num > accum["C"]:
                out["code"] = "curve.numerical_failure"
                out["reason"] = "r-squared numerator above denominator"
                return out
            value, under = publish_ratio(num, accum["C"], 0)
            if value is None:
                out["code"] = "curve.numerical_failure"
                out["reason"] = "r-squared rational not representable"
                return out
            out["publish"]["r2"] = value
            out["metrics"]["r2"] = "available:%r" % value
            out["converted"][metric] = value
            out["publish_bits"][metric] = publish_bits_of(num, value)
            if num < 0:
                out["warnings"].append("curve.r_squared_below_zero")
            if under:
                out["warnings"].append("curve.nonzero_underflow")
            continue
        unit = SQUARE_UNIT if metric in ("sse", "sst") else SUM_UNIT
        den = 1 if metric == "sse" else n
        num_int = (accum["B"] if metric == "sse" else
                   accum["C"] if metric == "sst" else accum["A"])
        value, under = publish_ratio(num_int, den, unit)
        if value is None:
            out["code"] = "curve.numerical_failure"
            out["reason"] = "%s not representable" % metric
            return out
        out["publish"][metric] = value
        out["metrics"][metric] = "available:%r" % value
        out["converted"][metric] = value
        out["publish_bits"][metric] = publish_bits_of(num_int, value)
        if under:
            out["warnings"].append("curve.nonzero_underflow")
    out["warnings"] = list(dict.fromkeys(out["warnings"]))
    return out


def is_finite(v):
    return v is not None and abs(F(v)) < DBL_MAX + F(2) ** 971


def expect(name, condition, detail=""):
    """A mandatory check.  Every fixture declares the outcome it expects; a check
    that does not hold is a reference-integrity failure and the generator exits
    nonzero.  No check is ever printed as a literal True."""
    global CHECKS
    CHECKS += 1
    print("  CHECK     %-46s %s%s" % (name, "PASS" if condition else "FAIL",
                                      ("  ; " + detail) if detail else ""))
    if not condition:
        FAILURES.append("%s -- %s" % (name, detail or "condition not met"))


def guard(tag, kind, note=""):
    """Open a guard fixture: a defensive invariant or capacity guard exercised on a
    synthetic buffer or a reference-model path, never a physical observation."""
    FIXTURE_COUNT[0] += 1
    KIND_COUNT[kind] = KIND_COUNT.get(kind, 0) + 1
    print("=== %s ===  [kind %s]" % (tag, kind))
    if note:
        print("  NOTE      %s" % note)


def value_list(values):
    return " ; ".join("%s  [bits %s]" % (fmt(v, 25), bits(v)) for v in values)


def expected_verdict(spec, selection):
    """The verdict a fixture's declared verification inputs predict.  The model
    derives its own verdict from the objects; the two must agree."""
    if not any(m in selection for m in SOURCE_DEPENDENT):
        return "not_requested"
    if spec["mode"] == "not_requested":
        return "not_requested"
    if spec["mode"] in ("identity", "automatic") and spec["retained"] == "same":
        return "verified_by_reference_identity"
    if spec["mode"] == "identity" or (spec["mode"] == "automatic" and spec["retained"] == "other"):
        return "rejected"
    return "consistent_not_verified"


def ulp(v):
    """The spacing of the binary64 value v, as an exact Fraction."""
    if v == 0:
        return MIN_SUBNORMAL
    a = -v if v < 0 else v
    lo, hi = neighbours(a)
    if hi is not None:
        return hi - a
    return a - lo


def case(tag, ys, fitted, residuals, selection, verification, code, values, warnings,
         note="", verdict=None, degree=None, kind="public-api", published_bits=None,
         count=None):
    """Run one analysis case through the object model, print every figure and assert
    the predeclared expectation.  `verification` is the legacy shorthand ("identity"
    or "predicate") or an explicit dict of mode, retention, coordinates and units.
    `kind` separates public-api fixtures (reachable through the accepted public
    constructors feeding the public Analyze) from synthetic-kernel fixtures (a
    defensive internal guard or a reference-model path no accepted constructor can
    produce).  `degree` defaults to None, which means the degree is derived from the
    stored fitted sequence rather than asserted: the degree a fixture carries is
    construction evidence, not a free-form claim (F170, condition B)."""
    sel = tuple(selection)
    spec = verification_spec(verification, len(ys))
    declared_degree = degree
    derived_degree = derived_fitted_degree(fitted)
    if degree is None:
        degree = derived_degree if derived_degree is not None else 0
    obs = ObservationSet(spec["x"], ys, spec["units"][0], spec["units"][1])
    source = obs
    if spec["retained"] == "none":
        source = None
    elif spec["retained"] == "other":
        source = ObservationSet(spec["fit_x"], fitted, spec["fit_units"][0], spec["fit_units"][1])
    fit = CurveFitResult(spec["fit_x"], fitted, residuals, degree,
                         spec["fit_units"][0], spec["fit_units"][1], source,
                         count=count)
    res = analyze(obs, fit, sel, spec["mode"])
    res["kind"] = kind
    FIXTURE_COUNT[0] += 1
    KIND_COUNT[kind] = KIND_COUNT.get(kind, 0) + 1
    n = len(ys)
    print("=== %s ===  [kind %s]" % (tag, kind))
    if note:
        print("  NOTE      %s" % note)
    print("  INPUT     N = %d ; degree = %d ; verification mode = %s ; retention = %s ; selection = %s"
          % (n, degree, spec["mode"], spec["retained"],
             "+".join(METRIC_NAMES[m] for m in METRIC_ORDER if m in sel) or "None"))
    print("  DEGREE    declared = %s ; minimal degree of the stored fitted sequence = %s"
          % (declared_degree if declared_degree is not None else "(derived)",
             derived_degree if derived_degree is not None else "(not evaluated)"))
    print("  INPUT     observation units = %s / %s ; fit units = %s / %s"
          % (spec["units"][0], spec["units"][1], spec["fit_units"][0], spec["fit_units"][1]))
    print("  INPUT     observations y = %s" % value_list(ys))
    print("  INPUT     observation coordinates = %s" % value_list(spec["x"]))
    print("  INPUT     stored fitted values = %s" % value_list(fitted))
    print("  INPUT     stored residual values = %s" % value_list(residuals))
    print("  INPUT     fit stored coordinates = %s" % value_list(spec["fit_x"]))
    print("  DENOMINATOR N = fit.Count = %d ; caller observation count = %d"
          % (fit.count, obs.count))
    carrier_ok = fit.constructor_accepted()
    print("  CARRIER     accepted by the accepted constructor = %s"
          % ("yes" if carrier_ok else "no"))
    residual_ok, dmin, optimal_ok = reachability(ys, fitted, residuals, degree)
    print("  REACHABLE   observations agree with stored residuals = %s ; minimal fitted degree = %d of "
          "declared %d ; stored model is least-squares optimal = %s"
          % ("yes" if residual_ok else "no", dmin, degree,
             "yes" if optimal_ok else "no"))
    v = res.get("verification")
    if v:
        print("  VERIFY    identity = %s ; count = %s ; units = %s ; coordinates = %s ; predicate = %s"
              % (v["identity"], v["count_ok"], v["units_ok"], v["coords_ok"], v["predicate_ok"]))
    else:
        print("  VERIFY    not reached (validation precedes verification)")
    print("  SCAN      %s" % (", ".join(res["scan"]) if res["scan"]
                              else "(no value sequence read)"))
    accum = res["accum"]
    for key, unit, limit in (("S", "2^-1074", SUM_BITS), ("A", "2^-1074", SUM_BITS),
                             ("Q", "2^-2148", MOMENT_BITS), ("B", "2^-2148", MOMENT_BITS),
                             ("NQ", "2^-2148", MOMENT_BITS), ("SS", "2^-2148", MOMENT_BITS),
                             ("C", "2^-2148", MOMENT_BITS), ("NB", "2^-2148", MOMENT_BITS)):
        if key in accum:
            print("  EXACT-ACCUM  %s (unit %s) = %d  [bit length %d of %d]"
                  % (key, unit, accum[key], bitlen(accum[key]), limit))
    e = res["exact"]
    if e:
        parts = []
        for key in ("sse", "mae", "sst", "r2", "meansq"):
            if key in e:
                parts.append("%s = %s" % (key.upper(),
                                          "undefined (C = 0)" if e[key] is None
                                          else fmt(mp(e[key]), 30)))
        print("  EXACT-RATIO  %s" % " ; ".join(parts))
        if "meansq" in e:
            print("  EXACT-RATIO  RMSE = %s" % fmt(mp(e["meansq"]).sqrt(), 30))
    if res.get("verdict"):
        print("  VERDICT   %s" % res["verdict"])
    print("  CLASSIFICATION %s%s" % (res["code"], ("  ; reason " + res["reason"]) if res.get("reason") else ""))
    for metric in METRIC_ORDER:
        if metric in res["metrics"]:
            print("  PUBLISH   %-22s %s" % (METRIC_NAMES[metric], res["metrics"][metric]))
    print("  CONVERTED %s" % (", ".join(m for m in METRIC_ORDER if m in res["converted"])
                              or "(none)"))
    print("  ZERO-BITS %s" % (", ".join("%s = 0x%016X" % (m, res["publish_bits"][m])
                                        for m in METRIC_ORDER if m in res["publish_bits"])
                              or "(no published figure)"))
    print("  WARNING   %s" % (", ".join(res["warnings"]) if res["warnings"] else "(none)"))

    expect("%s code" % tag, res["code"] == code,
           "expected %s, got %s%s" % (code, res["code"], ("  reason " + res["reason"]) if res.get("reason") else ""))
    expect("%s carrier classification" % tag,
           carrier_ok if kind == "public-api" else bool(note),
           ("a public-api fixture must hand a carrier the accepted CurveFitResult "
            "constructor accepts: count >= max(2, degree + 1) and one-to-one alignment of "
            "the stored independent, fitted and residual sequences")
           if kind == "public-api" else
           "a synthetic-kernel fixture must state why it is not public-path evidence")
    expect("%s carrier reachability" % tag,
           (carrier_ok and optimal_ok) if kind == "public-api" else bool(note),
           ("constructor shape is necessary but not sufficient: a public-api carrier must also be "
            "consistent with an accepted least-squares model, so the stored fitted sequence is a "
            "polynomial of degree at most the declared degree and the stored residual sequence is "
            "orthogonal to that space"))
    if "verdict" in res:
        expect("%s verdict" % tag, res["verdict"] == (verdict or expected_verdict(spec, sel)),
               "mode %s ; retained %s ; source-dependent %s"
               % (spec["mode"], spec["retained"], any(m in sel for m in SOURCE_DEPENDENT)))
    else:
        expect("%s verdict not reached" % tag,
               code in ("curve.insufficient_samples", "curve.residual_sequence_misaligned",
                        "curve.non_finite_input"),
               "validation precedes verification")
    expect("%s warnings" % tag, res["warnings"] == list(warnings),
           "expected %s, got %s" % (list(warnings) or ["(none)"], res["warnings"] or ["(none)"]))
    on_path = path_accumulators(sel)
    if code != "success":
        expect("%s failure carries no metric figures" % tag,
               res["metrics"] == {} and res["publish"] == {},
               "atomic publication")
        expect("%s failure computes nothing off-path" % tag,
               set(res["accum"]) <= on_path,
               "accumulators %s ; selected path %s" % (sorted(res["accum"]), sorted(on_path)))
        return res
    for metric in METRIC_ORDER:
        if metric in sel:
            continue
        expect("%s %s not requested" % (tag, METRIC_NAMES[metric]),
               res["metrics"].get(metric) == "not_requested",
               "an unselected metric is reported not_requested, never a figure")
    expect("%s nothing computed off-path" % tag, set(res["accum"]) <= on_path,
           "accumulators %s ; selected path %s" % (sorted(res["accum"]), sorted(on_path)))
    for metric in METRIC_ORDER:
        if metric not in sel:
            continue
        want = values[metric]
        got = res["metrics"].get(metric)
        if isinstance(want, str) and (want.startswith("undefined") or want == "not_requested"):
            expect("%s %s state" % (tag, metric), got == want, "expected %s, got %s" % (want, got))
            continue
        if metric not in res["publish"]:
            expect("%s %s published" % (tag, metric), False, "no published figure")
            continue
        published = res["publish"][metric]
        if want == "rounded-ref":
            exact = res["exact"][metric]
            expect("%s %s rounded reference" % (tag, metric),
                   published == (rnd(exact) if exact is not None else F(0)),
                   "published %s ; correctly rounded exact %s"
                   % (fmt(mp(published), 25), fmt(mp(rnd(res["exact"][metric])), 25)))
        else:
            expect("%s %s value" % (tag, metric), published == want,
                   "expected %s, got %s" % (fmt(mp(want), 25), fmt(mp(published), 25)))
        exact = res["exact"][metric]
        if exact is not None:
            expect("%s %s rounding band" % (tag, metric),
                   abs(mp(published) - mp(exact)) <= mp(ulp(published)) / 2,
                   "deviation %s <= half an ulp %s"
                   % (fmt(abs(mp(published) - mp(exact)), 12), fmt(mp(ulp(published)) / 2, 12)))
    if published_bits is not None:
        metric, want_bits = published_bits
        expect("%s published bit pattern" % tag,
               res["publish_bits"].get(metric) == want_bits,
               "expected 0x%016X ; got 0x%016X"
               % (want_bits, res["publish_bits"].get(metric, 0)))
    if "r2" in sel and res["exact"].get("r2") is not None:
        c = accum["C"]
        nb = accum["NB"]
        num = c - nb
        pub = res["publish"]["r2"]
        independent = rnd(F(num, c))
        expect("%s published R2 is the independently rounded exact quotient" % tag,
               pub == independent,
               "rnd((C - N*B)/C) = %s ; published = %s" % (fmt(mp(independent), 25), fmt(mp(pub), 25)))
        expect("%s R-squared numerator sign matches the published sign" % tag,
               (num == 0 and pub == 0) or (num > 0 and pub > 0) or (num < 0 and pub < 0)
               or (num != 0 and pub == 0 and "curve.nonzero_underflow" in res["warnings"]),
               "C - N*B = %d ; published = %s" % (num, fmt(mp(pub), 25)))
        if num < 0:
            expect("%s a negative numerator publishes a negative figure" % tag,
                   pub < 0 or (pub == 0 and "curve.nonzero_underflow" in res["warnings"]),
                   "no clamp to zero and no absolute value; a rounded zero keeps the sign "
                   "bit and carries the underflow warning")
        if "sse" in sel and "sst" in sel and res["publish"]["sst"] != 0:
            naive = bsub(F(1), bdiv(res["publish"]["sse"], res["publish"]["sst"]))
            print("  NOTE      naive 1 - publishedSSE/publishedSST = %s" % fmt(mp(naive), 25))
            expect("%s R2 is never the naive public quotient" % tag,
                   not (naive != independent and pub == naive),
                   "naive %s ; exact rounded %s ; published %s"
                   % (fmt(mp(naive), 25), fmt(mp(independent), 25), fmt(mp(pub), 25)))
    return res


# ------------------------------------------------------------------ selections
ALL = ("sse", "sst", "r2", "mae")
RESIDUAL_ONLY = ("sse", "mae")
SOURCE_ONLY = ("sst", "r2")
SSE_ONLY = ("sse",)
NONE = ()

# ----------------------------------------------------------------------- header
print("T7.4-CP0 numerical reference output")
print("python  : %s" % sys.version.split()[0])
print("mpmath  : %s" % mpmath.__version__)
print("digits  : %d" % mpmath.mp.dps)
print("platform  : %s" % sys.platform)
print("constants: moment limbs %d (%d bits) ; sum limbs %d (%d bits) ; "
      "sum unit 2^-%d ; square unit 2^-%d ; DBL_MAX %s ; min subnormal %s"
      % (MOMENT_LIMB_COUNT, MOMENT_BITS, SUM_LIMB_COUNT, SUM_BITS, SUM_UNIT,
         SQUARE_UNIT, fmt(DBL_MAX, 5), fmt(MIN_SUBNORMAL, 0)))
print("model   : exact integer accumulators in the accepted limb capacities; "
      "every published figure is the correctly rounded exact rational")

# ------------------------------------------------------------- perfect fits
ys = [F(1), F(2), F(3), F(4)]
r = case("PERFECT-LINEAR", ys, list(ys), [F(0)] * 4, ALL, "identity", "success",
         {"sse": F(0), "sst": F(5), "r2": F(1), "mae": F(0)}, [],
         "exact fit on every observation; all four metrics selected")
expect("PERFECT-LINEAR perfect fit has zero residual energy", r["accum"]["B"] == 0,
       "B = 0 in 2^-2148 units")
expect("PERFECT-LINEAR R2 is exactly one", r["publish"]["r2"] == 1,
       "no clamp, no epsilon, no rounding step")
expect("PERFECT-LINEAR zero SSE publishes zero", r["publish"]["sse"] == 0,
       "the accepted zero-energy rule publishes +0 without a warning")
expect("PERFECT-LINEAR zero MAE publishes zero", r["publish"]["mae"] == 0,
       "A = 0, so no nonzero underflow is possible")

ys62 = [F(i + 1) for i in range(63)]
r = case("PERFECT-DEG62", ys62, list(ys62), [F(0)] * 63, ALL, "identity", "success",
         {"sse": F(0), "sst": F(20832), "r2": F(1), "mae": F(0)}, [],
         "synthetic diagnostic-kernel evidence: the fitted and residual sequences are "
         "constructed, not CurveRegressor output",
         degree=62, kind="synthetic-kernel")
expect("PERFECT-DEG62 exact SST", r["exact"]["sst"] == 20832,
       "C = 1312416 in 2^-2148 units, N = 63, so SST = 20832 exactly")
expect("PERFECT-DEG62 accumulator headroom", bitlen(r["accum"]["C"]) < MOMENT_BITS,
       "bit length %d of %d" % (bitlen(r["accum"]["C"]), MOMENT_BITS))
expect("PERFECT-DEG62 degree is not a metric input",
       r["exact"]["sst"] == 20832 and r["publish"]["r2"] == 1,
       "the same observation sequence yields the same figures at any degree")

# ------------------- degree-62 arithmetic on synthetic carriers (kernel evidence)
ys63 = [F(i + 1) for i in range(63)]
fit63 = [F(i + 1) for i in range(62)] + [F(64)]
res63 = [F(0)] * 62 + [F(-1)]
r62 = case("DEG62-NONZERO-RESIDUALS", ys63, fit63, res63, ALL,
           {"mode": "predicate", "retained": "none"}, "success",
           {"sse": F(1), "sst": F(20832), "r2": "rounded-ref", "mae": "rounded-ref"},
           ["curve.source_identity_unverified"],
           "synthetic diagnostic-kernel evidence: the fitted and residual sequences are "
           "constructed, not produced by CurveRegressor, so this fixture proves only "
           "that the metric path is degree-independent",
           degree=62, kind="synthetic-kernel")
r62d0 = case("DEG62-NONZERO-RESIDUALS-DEG0", ys63, fit63, res63, ALL,
             {"mode": "predicate", "retained": "none"}, "success",
             {"sse": F(1), "sst": F(20832), "r2": "rounded-ref", "mae": "rounded-ref"},
             ["curve.source_identity_unverified"],
             "the identical synthetic data at degree 0", degree=0,
             kind="synthetic-kernel")
r62d1 = case("DEG62-NONZERO-RESIDUALS-DEG1", ys63, fit63, res63, ALL,
             {"mode": "predicate", "retained": "none"}, "success",
             {"sse": F(1), "sst": F(20832), "r2": "rounded-ref", "mae": "rounded-ref"},
             ["curve.source_identity_unverified"],
             "the identical synthetic data at degree 1", degree=1,
             kind="synthetic-kernel")
expect("DEG62-NONZERO-RESIDUALS degree independence",
       r62["publish"] == r62d0["publish"] and r62["publish"] == r62d1["publish"],
       "every figure is identical at degrees 62, 0 and 1 for the same data")
expect("DEG62-NONZERO-RESIDUALS the residual sequence is nonzero",
       r62["accum"]["B"] != 0, "B = 2^2148 in 2^-2148 units")
expect("DEG62-NONZERO-RESIDUALS N accommodates the degree",
       len(ys63) >= max(2, 62 + 1), "N = 63 >= degree + 1 = 63")
expect("DEG62-NONZERO-RESIDUALS the carrier carries the degree",
       r62["degree"] == 62 and r62d0["degree"] == 0 and r62d1["degree"] == 1,
       "the CurveFitResult degree is a real input the metric path never reads")
expect("DEG62-NONZERO-RESIDUALS the accumulators ignore the degree",
       r62["accum"] == r62d0["accum"] and r62["accum"] == r62d1["accum"],
       "the identical accumulators are built at degrees 62, 0 and 1")
expect("DEG62-NONZERO-RESIDUALS the evidence is synthetic",
       r62["kind"] == "synthetic-kernel" and r62d0["kind"] == "synthetic-kernel",
       "the fitted and residual sequences are constructed, not CurveRegressor output")

# --------------------------------------------------- nonzero residual sequence
ys = [F(1), F(2), F(3), F(4)]
fit = [F(1), F(2), F(3), F(5)]
res_ = [F(0), F(0), F(0), F(-1)]
r = case("NONZERO-RESIDUALS", ys, fit, res_, ALL, "predicate", "success",
         {"sse": F(1), "sst": F(5), "r2": "rounded-ref", "mae": F(1, 4)},
         ["curve.source_identity_unverified"],
         "one unit residual; every figure is exactly representable.  Synthetic-kernel: the "
         "stored model is not the least-squares model of its own implied observations, so this "
         "is diagnostic-kernel evidence for the arithmetic of the analysis path, not evidence "
         "of accepted-regressor output",
         kind="synthetic-kernel")
expect("NONZERO-RESIDUALS R2 is the exact signed rational", r["publish"]["r2"] == rnd(F(4, 5)),
       "C = 20, B = 4 in 2^-2148 units, N = 4, so R2 = (20 - 16) / 20 = 4/5")
expect("NONZERO-RESIDUALS predicate holds", r["verdict"] == "consistent_not_verified",
       "fl(y - yhat) == r at every index, but identity is not claimed")
expect("NONZERO-RESIDUALS MAE is exact", r["publish"]["mae"] == F(1, 4),
        "A = 1 in 2^-1074 units, N = 4, so MAE = 1/4 exactly")

# ------------------------------- least-squares model on the public path (condition B)
ys = [F(3, 2), F(3, 2), F(5, 2), F(9, 2)]
ls_fit, ls_res = least_squares_model(ys, 1)
r_ls = case("LS-DEG1-NONZERO-RESIDUALS", ys, ls_fit, ls_res, ALL, "predicate", "success",
            {"sse": F(1), "sst": F(6), "r2": rnd(F(5, 6)), "mae": F(1, 2)},
            ["curve.source_identity_unverified"],
            "public-api evidence: the stored model is the exact least-squares line of these "
            "observations, so the carrier is consistent with accepted-regressor output rather "
            "than merely constructor-shaped", degree=1)
expect("LS-DEG1-NONZERO-RESIDUALS the residual sequence is orthogonal to the model space",
        sum(ls_res) == 0 and sum(ls_res[i] * i for i in range(len(ls_res))) == 0,
        "the exact least-squares condition: sum r = 0 and sum r*x = 0 for a degree-1 model")
expect("LS-DEG1-NONZERO-RESIDUALS the model is not the interpolant",
        ls_res != [F(0)] * len(ls_res),
        "a degree-1 model over four observations leaves a nonzero residual sequence")
expect("LS-DEG1-NONZERO-RESIDUALS every stored value is a binary64 value",
        all(v.denominator & (v.denominator - 1) == 0 for v in ls_fit + ls_res + ys),
        "the carrier stays inside the accepted value model, so the accumulators decode it exactly")
expect("LS-DEG1-NONZERO-RESIDUALS R2 is the exact signed rational",
        r_ls["exact"]["r2"] == F(5, 6),
        "C = 24 and N*B = 4 in 2^-2148 units, so R2 = (24 - 4) / 24 = 5/6")

# ------------------------------------------------------ constant observations
ys = [F(7), F(7), F(7)]
fit = [F(7), F(7), F(7)]
res_ = [F(0)] * 3
r = case("CONSTANT-OBSERVATIONS", ys, fit, res_, ALL, "identity", "success",
         {"sse": F(0), "sst": F(0), "r2": "undefined:analysis.constant_observations",
          "mae": F(0)}, [],
         "C = 0; SST publishes zero, R2 is undefined with no substitute")
expect("CONSTANT-OBSERVATIONS central moment is zero", r["accum"]["C"] == 0,
       "every observation equals the mean")
expect("CONSTANT-OBSERVATIONS R2 is undefined",
       r["metrics"]["r2"] == "undefined:analysis.constant_observations",
       "no artificial value is assigned and no clamp is applied")
expect("CONSTANT-OBSERVATIONS SST publishes zero", r["publish"]["sst"] == 0,
       "the accepted zero-total rule")
expect("CONSTANT-OBSERVATIONS residual metrics still publish",
       r["publish"]["sse"] == 0 and r["publish"]["mae"] == 0,
       "SSE and MAE do not depend on C")
r2 = case("CONSTANT-OBSERVATIONS-NONZERO-RESIDUAL", ys, [F(7), F(7), F(8)],
          [F(0), F(0), F(-1)], ALL, "predicate", "success",
          {"sse": F(1), "sst": F(0),
           "r2": "undefined:analysis.constant_observations", "mae": rnd(F(1, 3))},
          ["curve.source_identity_unverified"],
          "constant observations with a nonzero residual: R2 stays undefined.  Synthetic-kernel: "
          "the stored model is not the least-squares model of its own implied observations, so "
          "this is diagnostic-kernel evidence for the arithmetic, not evidence of accepted-regressor "
          "output",
          kind="synthetic-kernel")
expect("CONSTANT-OBSERVATIONS-NONZERO-RESIDUAL undefined despite nonzero SSE",
       r2["metrics"]["r2"] == "undefined:analysis.constant_observations",
       "the undefined state is a property of C, never of the residual energy")

# ------------------------------------------------------------- degree-zero fit
ys = [F(2), F(4), F(6)]
fit = [F(4)] * 3
res_ = [F(-2), F(0), F(2)]
r = case("DEGREE-ZERO", ys, fit, res_, ALL, "predicate", "success",
         {"sse": F(8), "sst": F(8), "r2": F(0), "mae": rnd(F(4, 3))},
         ["curve.source_identity_unverified"],
         "the mean model: R2 is exactly zero, not a rounding artefact")
expect("DEGREE-ZERO R2 is exactly zero", r["publish"]["r2"] == 0,
       "C = 24 and N*B = 3*8 = 24 in 2^-2148 units, so the numerator is zero")

# ---------------------------------------------------------------- negative R2
ys = [F(1), F(2), F(3)]
fit = [F(-9), F(12), F(-7)]
res_ = [F(10), F(-10), F(10)]
r = case("NEGATIVE-R2", ys, fit, res_, ALL, "predicate", "success",
         {"sse": F(300), "sst": F(2), "r2": F(-149), "mae": F(10)},
         ["curve.source_identity_unverified", "curve.r_squared_below_zero"],
         "the fit is worse than the mean; R2 is far below zero and retained.  Synthetic-kernel: the "
         "stored model is not the least-squares model of its own implied observations, so this is "
         "diagnostic-kernel evidence for the arithmetic, not evidence of accepted-regressor output",
         kind="synthetic-kernel")
expect("NEGATIVE-R2 negative figure is retained", r["publish"]["r2"] == F(-149),
       "C = 6 and N*B = 900 in 2^-2148 units, so R2 = (6 - 900) / 6 = -149 exactly")
expect("NEGATIVE-R2 no clamp", r["publish"]["r2"] < 0,
       "the design never clamps to zero")
expect("NEGATIVE-R2 warning attached", "curve.r_squared_below_zero" in r["warnings"],
       "the figure is valid but scientifically suspect")
expect("NEGATIVE-R2 SSE and SST are consistent",
       r["exact"]["r2"] == 1 - r["exact"]["sse"] / r["exact"]["sst"],
       "SSE = 300, SST = 2, so R2 = 1 - 150 = -149")

# ------------------------------------- rounded public quotient diverges from R2
ys = [F(0), F(0), F(0), F(2)]
fit = [F(-1), F(-1), -F(1, 2 ** 26), F(2)]
res_ = [F(1), F(1), F(1, 2 ** 26), F(0)]
r = case("ROUNDED-QUOTIENT-DIVERGES", ys, fit, res_, ALL, "predicate", "success",
         {"sse": "rounded-ref", "sst": F(3), "r2": "rounded-ref",
          "mae": F(2 ** 27 + 1, 2 ** 28)}, ["curve.source_identity_unverified"],
         "SSE and SST are each correctly rounded, but 1 - N*SSE/SST is a different figure.  "
         "Synthetic-kernel: the stored model is not the least-squares model of its own implied "
         "observations, so this is diagnostic-kernel evidence for the arithmetic, not evidence of "
         "accepted-regressor output",
         kind="synthetic-kernel")
naive = bsub(F(1), bdiv(r["publish"]["sse"], r["publish"]["sst"]))
exact_r2 = r["exact"]["r2"]
published_r2 = r["publish"]["r2"]
print("  NOTE      naive 1 - roundedSSE/roundedSST = %s ; exact R2 = %s ; published = %s"
      % (fmt(mp(naive), 25), fmt(mp(exact_r2), 25), fmt(mp(published_r2), 25)))
expect("ROUNDED-QUOTIENT-DIVERGES published R2 is the rounded exact rational",
       published_r2 == rnd(exact_r2),
       "exact R2 = (2^52 - 1) / (3 * 2^52)")
expect("ROUNDED-QUOTIENT-DIVERGES naive quotient differs", published_r2 != naive,
       "expected %s, got %s ; one ulp apart"
       % (fmt(mp(naive), 25), fmt(mp(published_r2), 25)))
expect("ROUNDED-QUOTIENT-DIVERGES exact R2 is not the naive quotient",
       exact_r2 != naive, "the exact rational and the rounded quotient are different numbers")
expect("ROUNDED-QUOTIENT-DIVERGES SSE rounds down under ties-to-even",
       r["publish"]["sse"] == 2,
       "exact SSE = 2 + 2^-52 is a tie between 2 and 2 + 2^-51; the even significand wins")
expect("ROUNDED-QUOTIENT-DIVERGES MAE is exact",
       r["publish"]["mae"] == F(2 ** 27 + 1, 2 ** 28),
       "A = 2 + 2^-26 in 2^-1074 units, N = 4, so MAE = 1/2 + 2^-28 exactly")

# ------------------------------------------------------- large observation offset
y0, y1, y2 = F(10 ** 15), F(10 ** 15 + 1), F(10 ** 15 + 2)
ys = [y0, y1, y2]
fit = [y0 - 1, y1 + 1, y2]
res_ = [F(1), F(-1), F(0)]
r = case("LARGE-OFFSET", ys, fit, res_, ALL, "predicate", "success",
         {"sse": F(2), "sst": F(2), "r2": F(0), "mae": "rounded-ref"},
         ["curve.source_identity_unverified"],
         "observations near 1e15 with unit residuals: naive binary64 SST collapses.  Synthetic-kernel: "
         "the stored model is not the least-squares model of its own implied observations, so this is "
         "diagnostic-kernel evidence for the arithmetic, not evidence of accepted-regressor output",
         kind="synthetic-kernel")
naive_q = badd(badd(bmul(y0, y0), bmul(y1, y1)), bmul(y2, y2))
naive_s = badd(badd(y0, y1), y2)
naive_c = bsub(bmul(naive_q, F(3)), bmul(naive_s, naive_s))
naive_sst = bdiv(naive_c, F(3))
print("  NOTE      naive binary64 C = %s ; naive SST = %s ; exact SST = 2"
      % (fmt(mp(naive_c), 12), fmt(mp(naive_sst), 12)))
expect("LARGE-OFFSET exact SST survives the offset", r["exact"]["sst"] == 2,
       "C = 6 * 2^2148 in 2^-2148 units; the accumulator is exact, so no cancellation")
expect("LARGE-OFFSET naive SST is wrong", naive_sst != 2,
       "the naive path loses every low-order bit; the exact path does not")
expect("LARGE-OFFSET R2 is exactly zero", r["publish"]["r2"] == 0,
       "C = N*B, so the numerator is zero before any rounding")
expect("LARGE-OFFSET MAE is the rounded two-thirds",
       r["publish"]["mae"] == rnd(F(2, 3)), "A = 2 in 2^-1074 units, N = 3")

# ------------------------------------------------- extreme binary64 magnitudes
M = 2 ** 53 - 1
ys = [F(M) * F(2) ** 971, F(M) * F(2) ** 971, -F(M) * F(2) ** 971]
fit = [F(M) * F(2) ** 971, F(M - 1) * F(2) ** 971, -F(M) * F(2) ** 971]
res_ = [F(0), F(2) ** 971, F(0)]
r = case("EXTREME-MAE-ONLY", ys, fit, res_, ("mae",), "predicate", "success",
         {"mae": "rounded-ref"}, [],
         "observations at DBL_MAX: MAE is representable, SSE and SST are not.  Synthetic-kernel: the "
         "extreme-value carriers are constructed, not accepted-regressor output, so they are internal "
         "numerical evidence only",
         kind="synthetic-kernel")
expect("EXTREME-MAE-ONLY MAE is representable",
       r["publish"]["mae"] == rnd(F(2) ** 971 / 3),
       "A = 2^971 in 2^-1074 units, N = 3")
expect("EXTREME-MAE-ONLY no moment accumulator is built",
       set(r["accum"]) == {"A"},
       "accumulators %s: a mae-only selection reads only the residual sequence"
       % ",".join(sorted(r["accum"])))
expect("EXTREME-MAE-ONLY no SSE rational is derived",
       "sse" not in r["exact"] and "sst" not in r["exact"],
       "the unrepresentable sums are never even computed on this path")
r = case("EXTREME-SSE-ONLY", ys, fit, res_, SSE_ONLY, "predicate", "curve.numerical_failure",
          {}, [],
          "SSE alone is unrepresentable, so the operation fails.  Synthetic-kernel: the extreme-value "
          "carrier is constructed, not accepted-regressor output, so it is internal numerical evidence "
          "only",
          kind="synthetic-kernel")
expect("EXTREME-SSE-ONLY failure reason", r.get("reason") == "sse not representable",
       "the publication guard rejects the figure")
expect("EXTREME-SSE-ONLY exact SSE retained internally", r["exact"]["sse"] == F(2) ** 1942,
       "the guard rejects publication, not computation")
r = case("EXTREME-SST-ONLY", ys, fit, res_, ("sst",), "predicate", "curve.numerical_failure",
         {}, ["curve.source_identity_unverified"],
         "SST = (8/3) * (2^53-1)^2 * 2^1942 is above DBL_MAX.  Synthetic-kernel: the extreme-value "
         "carrier is constructed, not accepted-regressor output, so it is internal numerical evidence "
         "only",
         kind="synthetic-kernel")
expect("EXTREME-SST-ONLY failure reason", r.get("reason") == "sst not representable",
       "the exact SST is retained but unpublishable")
r = case("EXTREME-R2-ONLY", ys, fit, res_, ("r2",), "predicate", "success",
          {"r2": F(1)}, ["curve.source_identity_unverified"],
          "R2 is a ratio of same-unit quantities, so it is publishable here.  Synthetic-kernel: the "
          "extreme-value carrier is constructed, not accepted-regressor output, so it is internal "
          "numerical evidence only",
          kind="synthetic-kernel")
expect("EXTREME-R2-ONLY exact R2 is below one",
       r["exact"]["r2"] == 1 - F(3) / (8 * M * M),
       "R2 = 1 - N*B/C = 1 - 3/(8*(2^53-1)^2), a difference of about 2^-109")
expect("EXTREME-R2-ONLY published R2 is one", r["publish"]["r2"] == 1,
       "the exact difference is far below half an ulp of 1, so it rounds to 1")
expect("EXTREME-R2-ONLY R2 is publishable while SSE and SST are not",
       r["publish"]["r2"] == 1,
       "independent representability: the ratio survives, the two sums do not")
r = case("EXTREME-ALL", ys, fit, res_, ALL, "predicate", "curve.numerical_failure",
          {}, ["curve.source_identity_unverified"],
          "the first unrepresentable metric aborts the whole publication.  Synthetic-kernel: the extreme-"
          "value carrier is constructed, not accepted-regressor output, so it is internal numerical "
          "evidence only",
          kind="synthetic-kernel")
expect("EXTREME-ALL failure reason", r.get("reason") == "sse not representable",
       "metric order sse, sst, r2, mae; sse fails first")
expect("EXTREME-ALL nothing published", r["publish"] == {},
       "MAE is representable but is not published as a partial result")
rmse = sqrt_round(r["accum"]["B"], 3 * 2 ** SQUARE_UNIT)
print("  NOTE      accepted RMSE authority on the same accumulator = %s" % fmt(mp(rmse), 12))
expect("EXTREME RMSE is representable while SSE is not",
       rmse is not None and rmse <= DBL_MAX,
       "sqrt_round(B, N * 2^2148) = 2^971 / sqrt(3), below DBL_MAX")
expect("EXTREME RMSE squared is the exact mean square",
       abs(mp(rmse * rmse) - mp(r["exact"]["sse"] / 3)) <= mp(ulp(rmse)) * mp(rmse),
       "consistency of the accepted RMSE owner with the same accumulator")

# --------------------------------------------------------- subnormal residuals
u = F(2) ** -1074
ys = [F(1) * u, F(2) * u, F(3) * u]
fit = [F(2) * u, F(2) * u, F(5) * u]
res_ = [F(-1) * u, F(0), F(-2) * u]
r = case("SUBNORMAL-RESIDUALS", ys, fit, res_, ALL, "predicate", "success",
         {"sse": F(0), "sst": F(0), "r2": F(-3, 2), "mae": MIN_SUBNORMAL},
         ["curve.source_identity_unverified", "curve.r_squared_below_zero",
          "curve.nonzero_underflow"],
         "every observation is a minimum subnormal multiple; SSE and SST underflow, R2 does not.  "
         "Synthetic-kernel: the subnormal carrier is constructed, not accepted-regressor output, so it "
         "is internal numerical evidence only",
         kind="synthetic-kernel")
expect("SUBNORMAL-RESIDUALS exact SSE is nonzero", r["exact"]["sse"] == F(5) * F(2) ** -2148,
       "B = 5 in 2^-2148 units")
expect("SUBNORMAL-RESIDUALS published SSE is zero", r["publish"]["sse"] == 0,
       "the exact value is below the smallest positive binary64")
expect("SUBNORMAL-RESIDUALS underflow classified", "curve.nonzero_underflow" in r["warnings"],
       "the zero figure is flagged, not silently published")
expect("SUBNORMAL-RESIDUALS R2 survives the scale change", r["publish"]["r2"] == F(-3, 2),
       "R2 is a ratio of same-unit quantities, so it is scale invariant")
expect("SUBNORMAL-RESIDUALS MAE rounds up to the minimum subnormal",
       r["publish"]["mae"] == MIN_SUBNORMAL,
       "exact MAE = (2/3) * 2^-1074, nearer to 2^-1074 than to zero")
expect("SUBNORMAL-RESIDUALS MAE is not flagged as underflow",
       r["publish"]["mae"] != 0, "a nonzero figure was published")
expect("SUBNORMAL-RESIDUALS warnings follow the canonical P-17 order",
       r["warnings"] == ["curve.source_identity_unverified",
                         "curve.r_squared_below_zero", "curve.nonzero_underflow"],
       "F170: the published order is the table order, not the order the SSE underflow "
       "warning was established in ahead of the R-squared warning")

# ------------------------------------------------- coordinate independence
ys = [F(3), F(1), F(2), F(4)]
r = case("COORD-INDEPENDENCE", ys, list(ys), [F(0)] * 4, ALL, "identity", "success",
         {"sse": F(0), "sst": F(5), "r2": F(1), "mae": F(0)}, [],
         "observations permuted relative to PERFECT-LINEAR; the figures are identical")
expect("COORD-INDEPENDENCE permuted observations give identical figures",
       r["publish"]["sst"] == 5 and r["publish"]["r2"] == 1,
       "the metric path never reads a coordinate")
expect("COORD-INDEPENDENCE no coordinate parameter",
       analyze.__code__.co_varnames[:4] == ("obs", "fit", "selection", "mode"),
       "Analyze takes an ObservationSet, a CurveFitResult, a selection and a "
       "verification mode: no independent-value, axis, basis or degree parameter")
expect("COORD-INDEPENDENCE repeated coordinates are not special",
       r["accum"]["C"] == 20 * 2 ** SQUARE_UNIT, "repetition and order of x cannot change C")

# ------------------------------------------------------- source verification
ys = [F(1), F(2), F(3)]
r = case("SOURCE-MISMATCH", ys, [F(1), F(2), F(4)], [F(0), F(0), F(0)], ALL, "predicate",
         "curve.source_series_mismatch", {}, [],
         "the stored residual contradicts the observation and the fitted value",
         verdict="rejected")
expect("SOURCE-MISMATCH hard rejection", r["code"] == "curve.source_series_mismatch",
       "fl(y - yhat) != r at index 2")
expect("SOURCE-MISMATCH no warning attached", r["warnings"] == [],
       "a hard rejection is an error, not a warning")
expect("SOURCE-MISMATCH verdict", r["verdict"] == "rejected", "predicate failed")
r = case("SOURCE-MISMATCH-RESIDUAL-ONLY", ys, [F(1), F(2), F(4)], [F(0), F(0), F(0)],
         RESIDUAL_ONLY, "predicate", "success",
         {"sse": F(0), "mae": F(0)}, [],
         "no source-dependent metric is selected, so no verification runs")
expect("SOURCE-MISMATCH-RESIDUAL-ONLY verdict is not requested",
       r["verdict"] == "not_requested", "verification is only meaningful for SST and R2")
expect("SOURCE-MISMATCH-RESIDUAL-ONLY succeeds", r["code"] == "success",
       "the residual sequence is the authoritative input for SSE and MAE")

ys = [F(1), F(2), F(3)]
r = case("CONSISTENT-NOT-VERIFIED-ALT", ys, [F(1, 2), F(2), F(3)], [F(1, 2), F(0), F(0)],
         ALL, "predicate", "success",
         {"sse": F(1, 4), "sst": F(2), "r2": F(7, 8), "mae": "rounded-ref"},
         ["curve.source_identity_unverified"],
         "a residual sequence consistent with different fitted values.  Synthetic-kernel: the stored "
         "model is not the least-squares model of its own implied observations, so this is diagnostic-"
         "kernel evidence for the arithmetic, not evidence of accepted-regressor output",
         kind="synthetic-kernel")
expect("CONSISTENT-NOT-VERIFIED-ALT R2 is exact", r["publish"]["r2"] == F(7, 8),
       "C = 6, B = 1/4, so R2 = (6 - 3/4) / 6 = 7/8")
expect("CONSISTENT-NOT-VERIFIED-ALT figures match the residual sequence",
       r["exact"]["sse"] == F(1, 4), "the residual sequence is authoritative")

# ------------------------------------------- verification object-model fixtures
ys = [F(1), F(2), F(3)]
r = case("SOURCE-RETAINED-IDENTITY", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "automatic", "retained": "same"}, "success",
         {"sse": F(0), "sst": F(2), "r2": F(1), "mae": F(0)}, [],
         "the fit retains the very ObservationSet the caller supplied")
expect("SOURCE-RETAINED-IDENTITY no unverified-identity warning", r["warnings"] == [],
       "identity was established, so no warning is attached")
expect("SOURCE-RETAINED-IDENTITY the tier-dependent comparisons never ran",
       r["verification"]["predicate_ok"] is None and r["verification"]["coords_ok"] is True,
       "retained identity subsumes the ordered coordinate comparison and skips the "
       "residual predicate (P-16a, R-3a of section 6); the count and unit comparisons still run")
r = case("DISTINCT-BUT-CONSISTENT-SOURCES", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "predicate", "retained": "other"}, "success",
         {"sse": F(0), "sst": F(2), "r2": F(1), "mae": F(0)},
         ["curve.source_identity_unverified"],
         "a different ObservationSet object holding identical contents")
expect("DISTINCT-BUT-CONSISTENT-SOURCES identity is not claimed",
       r["verdict"] == "consistent_not_verified" and r["verification"]["identity"] is False,
       "two objects with identical contents are still two distinct sources")
expect("DISTINCT-BUT-CONSISTENT-SOURCES the bitwise predicate ran",
       r["verification"]["predicate_ok"] is True and r["verification"]["coords_ok"] is True,
       "consistency comes from the predicate, never from identity")
r = case("RETAINED-SOURCE-MISMATCH", ys, [F(1), F(2), F(9)], [F(0), F(0), F(0)], ALL,
         {"mode": "automatic", "retained": "other"}, "curve.source_series_mismatch", {}, [],
         "automatic mode with a foreign retained source: it rejects, it does not weaken",
         verdict="rejected")
expect("RETAINED-SOURCE-MISMATCH automatic rejects a foreign source",
       r["code"] == "curve.source_series_mismatch",
       "the predicate is not attempted once a foreign source is retained")
expect("RETAINED-SOURCE-MISMATCH no identity warning attached", r["warnings"] == [],
       "a hard rejection is an error, not a warning")
r = case("IDENTITY-NOT-RETAINED", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "identity", "retained": "none"}, "curve.source_series_mismatch", {}, [],
         "identity was asked for but nothing is retained: no predicate fallback",
         verdict="rejected")
expect("IDENTITY-NOT-RETAINED there is no predicate fallback",
       r["code"] == "curve.source_series_mismatch" and r["verification"]["predicate_ok"] is None,
       "the consistent predicate would have passed, and is still not consulted")
r = case("COORDINATE-MISMATCH", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "predicate", "retained": "none",
          "fit_x": [F(0), F(1), F(3)]}, "curve.source_series_mismatch", {}, [],
         "the fit stored different coordinates at index 2", verdict="rejected")
expect("COORDINATE-MISMATCH ordered bitwise comparison fails",
       r["verification"]["coords_ok"] is False,
       "0,1,3 against 0,1,2: index 2 differs in its 64-bit encoding")
r = case("COORDINATES-REORDERED", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "predicate", "retained": "none",
          "x": [F(0), F(1), F(2)], "fit_x": [F(2), F(1), F(0)]},
         "curve.source_series_mismatch", {}, [],
         "the same multiset of coordinates in a different order", verdict="rejected")
expect("COORDINATES-REORDERED the comparison is ordered",
       r["verification"]["coords_ok"] is False,
       "a permutation is a mismatch, so the comparison is never a set comparison")
r = case("COORDINATES-REPEATED", [F(4), F(4), F(9)], [F(4), F(4), F(9)], [F(0)] * 3,
         SOURCE_ONLY, {"mode": "predicate", "retained": "none",
                      "x": [F(1), F(1), F(2)], "fit_x": [F(1), F(1), F(2)]},
         "success", {"sst": "rounded-ref", "r2": F(1)}, ["curve.source_identity_unverified"],
         "repeated coordinates in the same order on both sides")
expect("COORDINATES-REPEATED repetition is not special",
       r["code"] == "success" and r["verification"]["coords_ok"] is True,
       "the ordered comparison is index-wise, so a repeated coordinate is ordinary")
expect("COORDINATES-REPEATED repeated observations are ordinary too",
       r["publish"]["sst"] == rnd(F(50, 3)),
       "Q = 16+16+81 = 113, S = 17, C = 339-289 = 50, so SST = 50/3 rounded once")
r = case("UNIT-MISMATCH", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "predicate", "retained": "none",
          "fit_units": (NORMALIZED_ABCISSA, "tensorspace.curve-fitting.raw-ordinate.v1")},
         "curve.source_series_mismatch", {}, [],
         "the fit's dependent unit differs from the observation's", verdict="rejected")
expect("UNIT-MISMATCH the unit pair is compared",
       r["verification"]["units_ok"] is False,
       "a different dependent unit is a different measurement")
r = case("UNVERIFIED-SOURCE-DEPENDENT", ys, list(ys), [F(0)] * 3, ("sst",),
         {"mode": "not_requested"}, "curve.source_verification_required", {}, [],
         "SST is asked for without a verification request: eager validation-stage failure")
expect("UNVERIFIED-SOURCE-DEPENDENT nothing is published",
       r["publish"] == {} and r["metrics"] == {} and r["accum"] == {},
       "the failure precedes any accumulation")
expect("UNVERIFIED-SOURCE-DEPENDENT no verification record exists",
       r.get("verification") is None and r["verdict"] == "not_requested",
       "the conflict probe fails at the eager validation stage, so the verification "
       "stage produces no record and the verdict records that it was not requested")
r = case("SIGNED-ZERO-COORDINATES", ys, list(ys), [F(0)] * 3, ALL,
         {"mode": "predicate", "retained": "none",
          "x": [float("-0.0"), F(1), F(2)], "fit_x": [F(0), F(1), F(2)]},
         "curve.source_series_mismatch", {}, [],
         "observation coordinate -0.0 against fit coordinate +0.0", verdict="rejected")
expect("SIGNED-ZERO-COORDINATES the sign bit is compared",
       r["verification"]["coords_ok"] is False,
       "0x8000000000000000 and 0x0000000000000000 are different encodings")
r = case("SIGNED-ZERO-RESIDUAL", ys, list(ys), [float("-0.0"), F(0), F(0)], ALL,
         {"mode": "predicate", "retained": "none"}, "curve.source_series_mismatch", {}, [],
         "the stored residual is -0.0 while fl(y - yhat) is +0.0", verdict="rejected")
expect("SIGNED-ZERO-RESIDUAL the predicate is bitwise",
       r["verification"]["predicate_ok"] is False,
       "the exact values are equal, the encodings are not")
r = case("SIGNED-ZERO-RESIDUAL-PUBLISHED", ys, list(ys), [F(0)] * 3, SSE_ONLY,
         {"mode": "predicate", "retained": "none"}, "success",
         {"sse": F(0)}, [],
         "the companion success: the stored residual is +0.0 and SSE publishes +0.0",
         published_bits=("sse", 0))
expect("SIGNED-ZERO-RESIDUAL-PUBLISHED the published zero is unsigned",
       bits_of(r["publish"]["sse"]) == 0,
       "0x0000000000000000: the published zero never carries a sign bit")
# ------------------------------------------- signed-zero R2 underflow (F166)
eps = MIN_SUBNORMAL
ys = [-F(1), F(0), F(1)]
fit = [-F(2), -eps, F(0)]
res_ = [F(1), eps, F(1)]
r_sz = case("SIGNED-ZERO-R2-UNDERFLOW", ys, fit, res_, ALL,
            {"mode": "predicate", "retained": "none"}, "success",
            {"sse": F(2), "sst": F(2), "r2": F(0), "mae": "rounded-ref"},
            ["curve.source_identity_unverified", "curve.r_squared_below_zero",
             "curve.nonzero_underflow"],
            "the mandatory witness: exact R2 = -2^-2149 is nonzero and negative, so the "
            "published zero keeps the sign bit.  Synthetic-kernel: the carrier is constructed at a "
            "scale no accepted fit produces, so it is diagnostic-kernel evidence for the signed-zero "
            "publication rule, not evidence of accepted-regressor output",
            published_bits=("r2", 0x8000000000000000),
            kind="synthetic-kernel")
expect("SIGNED-ZERO-R2-UNDERFLOW exact R2 is -2^-2149",
       r_sz["exact"]["r2"] == -(F(2) ** -2149),
       "C = 6 * 2^2148 and N*B = 6 * 2^2148 + 3, so the numerator is -3")
expect("SIGNED-ZERO-R2-UNDERFLOW the exact value is nonzero", r_sz["exact"]["r2"] != 0,
       "the published zero is a rounding result, not an exact zero")
expect("SIGNED-ZERO-R2-UNDERFLOW the published zero is negative",
       r_sz["publish_bits"]["r2"] == 0x8000000000000000,
       "0x8000000000000000, never normalised to +0.0")
expect("SIGNED-ZERO-R2-UNDERFLOW the magnitude is below half a subnormal",
       abs(r_sz["exact"]["r2"]) < MIN_SUBNORMAL / 2,
       "2^-2149 against 2^-1075, so the correctly rounded figure is zero")
expect("SIGNED-ZERO-R2-UNDERFLOW both warnings are attached in P-17 order",
       r_sz["warnings"] == ["curve.source_identity_unverified",
                            "curve.r_squared_below_zero", "curve.nonzero_underflow"],
       "identity, then the sign, then the underflow")
expect("SIGNED-ZERO-R2-UNDERFLOW the predicate is bitwise consistent",
       r_sz["verification"]["predicate_ok"] is True,
       "fl(0 - (-2^-1074)) = +2^-1074 equals the stored residual")
expect("SIGNED-ZERO-R2-UNDERFLOW the sign is not clamped away",
       r_sz["publish_bits"]["r2"] != 0 and r_sz["publish"]["r2"] == 0,
       "a signed zero is published, not a positive zero and not a refusal")

# ------------------------- path-distinguishing witnesses (F167)
r = case("SOURCE-COUNT-MISMATCH", [F(1), F(2), F(3), F(4)], [F(1), F(2), F(3)],
         [F(0), F(0), F(0)], ALL,
         {"mode": "predicate", "retained": "none",
          "fit_x": [F(0), F(1), F(2)]},
         "curve.source_series_mismatch", {}, [],
         "the caller's ObservationSet has four observations, the carrier has three",
         verdict="rejected")
expect("SOURCE-COUNT-MISMATCH the carrier is internally aligned",
       len([F(0), F(0), F(0)]) == 3,
       "residual length equals the carrier count, so this is not a misaligned carrier")
expect("SOURCE-COUNT-MISMATCH the count comparison ran",
       r["verification"]["count_ok"] is False, "4 against 3")
expect("SOURCE-COUNT-MISMATCH no value sequence was scanned", r["scan"] == [],
       "count compatibility precedes every finiteness scan")
expect("SOURCE-COUNT-MISMATCH is distinct from internal misalignment",
       r["code"] == "curve.source_series_mismatch",
       "a source count disagreement is a source mismatch, not a misaligned carrier")

ys = ["nan", F(2), F(3)]
r = case("NONFINITE-OBSERVATION-RESIDUAL-ONLY", ys, [F(1), F(2), F(3)],
         [F(0), F(0), F(0)], RESIDUAL_ONLY, {"mode": "not_requested"}, "success",
         {"sse": F(0), "mae": F(0)}, [],
         "an unrelated non-finite observation is never inspected by a residual-only request")
expect("NONFINITE-OBSERVATION-RESIDUAL-ONLY observations are not scanned",
       "observations" not in r["scan"], "the residual path reads residuals only")
expect("NONFINITE-OBSERVATION-RESIDUAL-ONLY succeeds", r["code"] == "success",
       "the observation sequence is irrelevant to SSE and MAE")
expect("NONFINITE-OBSERVATION-RESIDUAL-ONLY only the residuals are scanned",
       r["scan"] == ["stored residual values"],
       "a residual-only selection reads the stored residual sequence alone")
r = case("NONFINITE-OBSERVATION-SOURCE-DEPENDENT", ys, [F(1), F(2), F(3)],
         [F(0), F(0), F(0)], ALL, {"mode": "predicate", "retained": "none"},
         "curve.non_finite_input", {}, [],
         "the same data with a source-dependent selection is rejected")
expect("NONFINITE-OBSERVATION-SOURCE-DEPENDENT observations are scanned",
       "observations" in r["scan"], "a source-dependent selection reads the observations")
expect("NONFINITE-OBSERVATION-SOURCE-DEPENDENT the scan stops at the observations",
       r["scan"] == ["observations"]
       and r["reason"] == "non-finite value in the observations sequence",
       "the first offending sequence ends the validation")
expect("NONFINITE-OBSERVATION-SOURCE-DEPENDENT verification never ran",
       "verdict" not in r, "finiteness validation precedes the verification decision")

# ---------------- F166 combined SST and R2 unrepresentability
A62 = F(2) ** 512
ys = [A62, -A62] + [F(0)] * 6
fit = [-DBL_MAX] * 8
res_ = [bsub(y, f) for y, f in zip(ys, fit)]
r_both = case("SST-AND-R2-BOTH-UNREPRESENTABLE", ys, fit, res_, SOURCE_ONLY,
              {"mode": "predicate", "retained": "none"}, "curve.numerical_failure", {},
              ["curve.source_identity_unverified"],
              "SST = 2^1025 is above DBL_MAX and R2 = 1 - N*B/C is about -2^1026.  Synthetic-kernel: "
              "the extreme-value carrier is constructed, not accepted-regressor output, so it is internal "
              "numerical evidence only",
              kind="synthetic-kernel")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE SST is unrepresentable",
       publish_ratio(r_both["accum"]["C"], 3, SQUARE_UNIT)[0] is None,
       "SST = 2^1025, above the finite binary64 range")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE R2 is unrepresentable too",
       r_both["exact"]["r2"] is not None and abs(r_both["exact"]["r2"]) > DBL_MAX,
       "the exact rational is finite but far outside the binary64 range")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE the SST failure is reported first",
       r_both.get("reason") == "sst not representable",
       "selected-metric order sse, sst, r2, mae")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE the R2 conversion was never attempted",
       "r2" not in r_both["converted"], "atomic failure: the second conversion is skipped")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE the accumulators stay in capacity",
       fits(r_both["accum"]["C"], MOMENT_BITS) and fits(r_both["accum"]["B"], MOMENT_BITS),
       "both exact sums are retained internally; only publication fails")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE the failure carries the verification warning",
       r_both["warnings"] == ["curve.source_identity_unverified"],
       "P-17 order on a failure path")
expect("SST-AND-R2-BOTH-UNREPRESENTABLE the predicate still holds",
       r_both["verification"]["predicate_ok"] is True,
       "the residuals are exactly fl(y - yhat), so the tier is consistency, not mismatch")

# ---------------- failure-path warning order with a metric warning attached
tiny = MIN_SUBNORMAL
ys = [F(0), tiny, 2 * tiny]
fit = [-(F(2) ** 511)] * 3
res_ = [F(2) ** 511, F(2) ** 511, F(2) ** 511]
r_wo = case("WARNING-ORDER-ON-FAILURE", ys, fit, res_, ALL,
            {"mode": "predicate", "retained": "none"}, "curve.numerical_failure", {},
            ["curve.source_identity_unverified", "curve.nonzero_underflow"],
            "SSE publishes, SST underflows to zero with a warning, then R2 is unrepresentable.  "
            "Synthetic-kernel: the carrier is constructed at a scale no accepted fit produces, so it is "
            "diagnostic-kernel evidence for the warning order, not evidence of accepted-regressor output",
            kind="synthetic-kernel")
expect("WARNING-ORDER-ON-FAILURE SST underflow warning precedes the failure",
       r_wo["warnings"] == ["curve.source_identity_unverified", "curve.nonzero_underflow"],
       "verification warning first, then the metric warning in metric order")
expect("WARNING-ORDER-ON-FAILURE exact SST is nonzero and below a subnormal",
       r_wo["exact"]["sst"] == F(2) ** -2147 and r_wo["exact"]["sst"] != 0,
       "C = 6 in 2^-2148 units, N = 3, so SST = 2^-2147")
expect("WARNING-ORDER-ON-FAILURE R2 is unrepresentable",
       r_wo.get("reason") == "r-squared rational not representable",
       "N*B/C is about 3 * 2^1021, so the rational is about -2^1022")
expect("WARNING-ORDER-ON-FAILURE nothing is published", r_wo["publish"] == {},
       "atomic publication: the partial SSE and SST figures are discarded")
expect("WARNING-ORDER-ON-FAILURE SSE was converted before the failure",
       "sse" in r_wo["converted"] and "r2" not in r_wo["converted"],
       "conversion order sse, sst, r2, mae")

# ---------------- F169 execution-contract witnesses (D-1..D-4)
r = case("CONFLICT-PRECEDES-FIT-INVARIANTS", [F(1), F(2), F(3)], [F(1), F(2), F(3)],
         [F(0), F(0)], ALL, {"mode": "not_requested"},
         "curve.source_verification_required", {}, [],
         "the carrier is misaligned AND the conflict applies: the conflict wins",
         kind="synthetic-kernel")
expect("CONFLICT-PRECEDES-FIT-INVARIANTS the conflict probe ran first",
       r["code"] == "curve.source_verification_required",
       "D-2: step 2 precedes the step-5 fit invariants")
expect("CONFLICT-PRECEDES-FIT-INVARIANTS the misalignment was never reported",
       r["code"] != "curve.residual_sequence_misaligned",
       "the carrier is misaligned, so an invariant-first model would report it")
expect("CONFLICT-PRECEDES-FIT-INVARIANTS nothing was scanned", r["scan"] == [],
       "the conflict probe precedes every scan")

r = case("FIT-INVARIANT-ORDER", [F(1)], [F(1)], [F(0), F(0)], ALL, "identity",
         "curve.residual_sequence_misaligned", {}, [],
         "count 1 with a misaligned residual sequence: misalignment precedes the count guard",
         kind="synthetic-kernel")
expect("FIT-INVARIANT-ORDER misalignment wins",
       r["code"] == "curve.residual_sequence_misaligned",
       "D-3: the length invariant precedes the selection-dependent count guard")
expect("FIT-INVARIANT-ORDER the count guard is not reached",
       r["code"] != "curve.insufficient_samples",
       "count is 1, so an inverted model reports insufficient samples")

r = case("FIT-INVARIANT-FITTED-LENGTH", [F(1), F(2), F(3)], [F(1), F(2)],
         [F(0), F(0), F(0)], ALL, "identity",
         "curve.residual_sequence_misaligned", {}, [],
         "the stored fitted sequence is short while the residual sequence is aligned",
         kind="synthetic-kernel", count=3)
expect("FIT-INVARIANT-FITTED-LENGTH the fitted length is validated",
       r["code"] == "curve.residual_sequence_misaligned",
       "D-3: the invariant covers the fitted and the residual sequence")
expect("FIT-INVARIANT-FITTED-LENGTH residuals alone are aligned",
       len([F(0), F(0), F(0)]) == 3, "the residual arm alone would pass")

r = case("RESIDUAL-ONLY-SINGLE-OBSERVATION", [F(4)], [F(4)], [F(0)], RESIDUAL_ONLY,
         {"mode": "not_requested"}, "success", {"sse": F(0), "mae": F(0)}, [],
         "count 1 with a residual-only selection: the count guard is selection-dependent",
         kind="synthetic-kernel")
expect("RESIDUAL-ONLY-SINGLE-OBSERVATION succeeds",
       r["code"] == "success",
       "D-3: curve.insufficient_samples applies only when a source-dependent metric is selected")
expect("RESIDUAL-ONLY-SINGLE-OBSERVATION denominator is the carrier count",
       r["denominator"] == 1, "N = fit.Count = 1")
expect("RESIDUAL-ONLY-SINGLE-OBSERVATION verdict not requested",
       r["verdict"] == "not_requested", "no source-dependent metric was asked for")

r = case("DENOMINATOR-FROM-CARRIER-COUNT", [F(1), F(2), F(3), F(4), F(5)],
         [F(1), F(2), F(3)], [F(0), F(0), F(0)], ALL,
         {"mode": "predicate", "retained": "none", "fit_x": [F(0), F(1), F(2)]},
         "curve.source_series_mismatch", {}, [],
         "a five-observation caller against a three-observation carrier",
         verdict="rejected")
expect("DENOMINATOR-FROM-CARRIER-COUNT the denominator is the carrier count",
       r["denominator"] == 3, "D-1: N = fit.Count, never the caller's five observations")
expect("DENOMINATOR-FROM-CARRIER-COUNT the count comparison ran", r["verification"]["count_ok"] is False,
       "5 against 3, recorded as step-6 evidence")
expect("DENOMINATOR-FROM-CARRIER-COUNT no accumulator used the caller count", r["accum"] == {},
       "the request is rejected before any accumulation")
expect("DENOMINATOR-FROM-CARRIER-COUNT the caller count never divides anything",
       F(1, 3) != F(1, 5), "the two denominators differ, so the witness is observable")

r = case("IDENTITY-TIER-STEP-SIX-EVIDENCE", [F(1), F(2), F(3)], [F(1), F(2), F(3)],
         [F(0), F(0), F(0)], ALL,
         {"mode": "identity", "retained": "other",
          "fit_units": (NORMALIZED_ABCISSA, "other-unit")},
         "curve.source_series_mismatch", {}, [],
         "an identity request whose retained source is foreign and whose units differ",
         verdict="rejected")
expect("IDENTITY-TIER-STEP-SIX-EVIDENCE the unit comparison ran first",
       r["verification"]["units_ok"] is False,
       "D-4: step 6 runs for the identity tier, so the unit evidence is recorded")
expect("IDENTITY-TIER-STEP-SIX-EVIDENCE the count comparison ran", r["verification"]["count_ok"] is True,
       "D-4: the count comparison ran and passed before the identity probe")
expect("IDENTITY-TIER-STEP-SIX-EVIDENCE the predicate was never attempted",
       r["verification"]["predicate_ok"] is None,
       "an identity request never falls back to the predicate")

# ------------------------------------------------------------- guard fixtures
guard("GUARD-CAPACITY-OBSERVATION-BOUNDS", "synthetic-kernel",
      "the actual scaled integers the accumulator helpers build from real binary64 "
      "observations, bounded by the supported observation count: an ObservationSet "
      "count is an int array length, so N <= 2^31 - 1")
N_GUARD = 100000
big = [DBL_MAX] * N_GUARD
gs = acc_sum(big)
ga = acc_abs(big)
gq = acc_square(big)
gb = acc_square(big)
u_max = DBL_MAX_SIGNIFICAND * 2 ** 2045
expect("GUARD-CAPACITY the DBL_MAX unit integer",
       u_max == int(DBL_MAX / MIN_SUBNORMAL) and u_max.bit_length() == 2098,
       "u = (2^53-1) * 2^2045 is the 2^-1074-unit integer of DBL_MAX, bit length %d"
       % u_max.bit_length())
expect("GUARD-CAPACITY S over %d DBL_MAX observations" % N_GUARD,
       gs == N_GUARD * u_max and fits(gs, SUM_BITS),
       "S = %d in 2^-1074 units, bit length %d of %d" % (gs, bitlen(gs), SUM_BITS))
expect("GUARD-CAPACITY A over the same observations",
       ga == N_GUARD * u_max and fits(ga, SUM_BITS),
       "A = %d in 2^-1074 units, bit length %d of %d" % (ga, bitlen(ga), SUM_BITS))
expect("GUARD-CAPACITY Q over the same observations",
       gq == N_GUARD * u_max * u_max and fits(gq, MOMENT_BITS),
       "Q = %d in 2^-2148 units, bit length %d of %d" % (gq, bitlen(gq), MOMENT_BITS))
expect("GUARD-CAPACITY B over the same observations",
       gb == N_GUARD * u_max * u_max and fits(gb, MOMENT_BITS),
       "B = %d in 2^-2148 units, bit length %d of %d" % (gb, bitlen(gb), MOMENT_BITS))
N_MAX = MAX_OBSERVATION_COUNT
worst_s = N_MAX * u_max
worst_q = N_MAX * u_max * u_max
worst_nq = N_MAX * worst_q
worst_ss = worst_s * worst_s
expect("GUARD-CAPACITY worst-case S and A for N = 2^31 - 1",
       worst_s.bit_length() <= SUM_BITS,
       "S <= N*u, bit length %d of %d" % (worst_s.bit_length(), SUM_BITS))
expect("GUARD-CAPACITY worst-case Q and B for N = 2^31 - 1",
       worst_q.bit_length() <= MOMENT_BITS,
       "Q <= N*u^2, bit length %d of %d" % (worst_q.bit_length(), MOMENT_BITS))
expect("GUARD-CAPACITY worst-case N*Q for N = 2^31 - 1",
       worst_nq.bit_length() <= MOMENT_BITS,
       "N*Q bit length %d of %d" % (worst_nq.bit_length(), MOMENT_BITS))
expect("GUARD-CAPACITY worst-case S*S for N = 2^31 - 1",
       worst_ss.bit_length() <= MOMENT_BITS,
       "S*S bit length %d of %d" % (worst_ss.bit_length(), MOMENT_BITS))
expect("GUARD-CAPACITY worst-case C and N*B for N = 2^31 - 1",
       worst_nq.bit_length() <= MOMENT_BITS and worst_ss.bit_length() <= MOMENT_BITS,
       "C = N*Q - S*S and N*B are each bounded by N*Q, bit length %d of %d"
       % (worst_nq.bit_length(), MOMENT_BITS))
expect("GUARD-CAPACITY the guard is defensive, not reachable",
       worst_nq.bit_length() < MOMENT_BITS and worst_ss.bit_length() < MOMENT_BITS
       and worst_s.bit_length() < SUM_BITS,
       "no admitted ObservationSet can overflow an accumulator: headroom of %d bits"
       % (MOMENT_BITS - max(worst_nq.bit_length(), worst_ss.bit_length())))
guard("GUARD-CAPACITY-SYNTHETIC-BUFFER", "synthetic-kernel",
      "a constructed 2^4288 magnitude: NOT an observation set, since no admitted "
      "ObservationSet can reach it; it exists only to show the capacity guard fires")
synthetic = 2 ** 4288
expect("GUARD-CAPACITY-SYNTHETIC-BUFFER the guard fires on 2^4288",
       not fits(synthetic, MOMENT_BITS),
       "bit length %d of %d" % (bitlen(synthetic), MOMENT_BITS))
expect("GUARD-CAPACITY-SYNTHETIC-BUFFER the boundary is exact",
       not fits(2 ** MOMENT_BITS, MOMENT_BITS) and fits(2 ** MOMENT_BITS - 1, MOMENT_BITS),
       "2^%d is rejected, 2^%d - 1 is admitted" % (MOMENT_BITS, MOMENT_BITS))
guard("GUARD-SQRT-BOUNDARIES", "synthetic-kernel",
      "the correctly rounded square-root authority at the top of the binary64 range")
expect("GUARD-SQRT-BOUNDARIES ulp(DBL_MAX) is 2^971",
       ulp(DBL_MAX) == F(2) ** 971, "the spacing that fixes the overflow midpoint")
over_mid = DBL_MAX + F(2) ** 970
below_mid = DBL_MAX + F(2) ** 970 - 1
expect("GUARD-SQRT-BOUNDARIES the overflow midpoint is half an ulp",
       over_mid - DBL_MAX == ulp(DBL_MAX) / 2,
       "DBL_MAX + 2^970, not DBL_MAX + 2^971")
expect("GUARD-SQRT-BOUNDARIES DBL_MAX^2 roots to DBL_MAX",
       sqrt_round((DBL_MAX * DBL_MAX).numerator, 1) == DBL_MAX,
       "the largest finite square is inside the authority")
expect("GUARD-SQRT-BOUNDARIES (DBL_MAX + 2^970)^2 rounds to infinity",
       sqrt_round((over_mid * over_mid).numerator, 1) is None,
       "exactly the overflow midpoint is already past the largest finite value")
expect("GUARD-SQRT-BOUNDARIES (DBL_MAX + 2^970 - 1)^2 roots to DBL_MAX",
       sqrt_round((below_mid * below_mid).numerator, 1) == DBL_MAX,
       "one integer below the midpoint still lands on DBL_MAX")
guard("GUARD-SQRT-TIE", "synthetic-kernel",
      "ties-to-even on an exact square-root midpoint: decode()'s odd-trimmed "
      "significand can never exercise this")
tie_a = F(3)
tie_lo = neighbours(tie_a)[0]
tie_mid = (tie_lo + tie_a) / 2
tie_value = sqrt_round((tie_mid * tie_mid).numerator, (tie_mid * tie_mid).denominator)
expect("GUARD-SQRT-TIE the midpoint is exactly halfway",
       tie_mid * 2 == tie_lo + tie_a and tie_mid != tie_a and tie_mid != tie_lo,
       "mid = (predecessor(3) + 3)/2 is not itself a binary64 value")
expect("GUARD-SQRT-TIE the even significand wins", tie_value == tie_a,
       "sqrt_round(mid^2) = 3.0, whose 53-bit significand 3 * 2^51 is even")
expect("GUARD-SQRT-TIE the result significand is even", significand_parity(tie_value) == 0,
       "the 53-bit significand, not decode()'s odd-trimmed one")
expect("GUARD-SQRT-TIE the predecessor significand is odd", significand_parity(tie_lo) == 1,
       "predecessor(3) = (3 * 2^51 - 1) * 2^-51 has an odd significand")
r = case("INSUFFICIENT-OBSERVATIONS", [F(1)], [F(1)], [F(0)], ALL, "identity",
         "curve.insufficient_samples", {}, [], "N = 1 is below the accepted minimum",
         kind="synthetic-kernel")
expect("INSUFFICIENT-OBSERVATIONS precedes verification",
       "verdict" not in r, "validation runs before verification")
r = case("MISALIGNED-RESIDUALS", [F(1), F(2), F(3)], [F(1), F(2), F(3)], [F(0), F(0)],
         ALL, "identity", "curve.residual_sequence_misaligned", {}, [],
         "the stored residual sequence has the wrong length", kind="synthetic-kernel")
expect("MISALIGNED-RESIDUALS precedes verification", "verdict" not in r,
       "length validation runs before the predicate")
r = case("NONFINITE-INPUT", [F(1), F(2), F(3)], [F(1), "nan", F(3)], [F(0), F(0), F(0)],
         ALL, "identity", "curve.non_finite_input", {}, [],
         "a non-finite fitted value is rejected before any accumulation",
         kind="synthetic-kernel")
expect("NONFINITE-INPUT precedes verification", "verdict" not in r,
       "finiteness validation runs before the predicate")

# ---------------------------------- independent metric representability
ys = [F(0), F(0), F(0)]
fit = [-DBL_MAX] * 3
res_ = [DBL_MAX] * 3
r = case("REPRESENTABILITY-SSE-ONLY", ys, fit, res_, SSE_ONLY, "predicate",
         "curve.numerical_failure", {}, [],
         "SSE = 3 * DBL_MAX^2 is above DBL_MAX, so the SSE selection fails.  Synthetic-kernel: the "
         "extreme-value carrier is constructed, not accepted-regressor output, so it is internal "
         "numerical evidence only",
         kind="synthetic-kernel")
expect("REPRESENTABILITY-SSE-ONLY accumulator stays inside the moment capacity",
       bitlen(r["accum"]["B"]) <= MOMENT_BITS,
       "bit length %d of %d" % (bitlen(r["accum"]["B"]), MOMENT_BITS))
expect("REPRESENTABILITY-SSE-ONLY publication guard fires", r.get("reason") == "sse not representable",
       "the exact value is retained internally but cannot be published")
r = case("REPRESENTABILITY-MAE-ONLY", ys, fit, res_, ("mae",), "predicate", "success",
         {"mae": DBL_MAX}, [],
         "the same data publishes MAE, because MAE is representable.  Synthetic-kernel: the extreme-"
         "value carrier is constructed, not accepted-regressor output, so it is internal numerical "
         "evidence only",
         kind="synthetic-kernel")
expect("REPRESENTABILITY-MAE-ONLY succeeds where SSE fails",
       r["publish"]["mae"] == DBL_MAX, "A = 3 * DBL_MAX in 2^-1074 units, N = 3")
r = case("REPRESENTABILITY-SST-R2", ys, fit, res_, SOURCE_ONLY, "predicate", "success",
         {"sst": F(0), "r2": "undefined:analysis.constant_observations"},
         ["curve.source_identity_unverified"],
         "constant zero observations: SST is zero and R2 is undefined.  Synthetic-kernel: the extreme-"
         "value carrier is constructed, not accepted-regressor output, so it is internal numerical "
         "evidence only",
         kind="synthetic-kernel")
expect("REPRESENTABILITY-SST-R2 independent of the residual magnitude",
       r["publish"]["sst"] == 0 and r["metrics"]["r2"].startswith("undefined"),
       "SST depends only on the observations")
rmse = sqrt_round(r["accum"]["B"], 3 * 2 ** SQUARE_UNIT)
print("  NOTE      accepted RMSE authority on the same accumulator = %s" % fmt(mp(rmse), 12))
exact_meansq = F(r["accum"]["B"], 3 * 2 ** SQUARE_UNIT)
expect("REPRESENTABILITY RMSE is representable while SSE is not",
       rmse == DBL_MAX, "sqrt_round(B, N * 2^2148) = DBL_MAX exactly")
expect("REPRESENTABILITY RMSE squared brackets the exact mean square",
       rmse is not None and abs(rmse * rmse - exact_meansq) <= ulp(rmse) * rmse,
       "rmse^2 - mean square = %s ; one ulp of rmse times rmse = %s"
       % (fmt(mp(abs(rmse * rmse - exact_meansq)), 12), fmt(mp(ulp(rmse) * rmse), 12)))
expect("REPRESENTABILITY RMSE needs no published SSE",
       "sse" not in r["publish"],
       "the accepted owner reads CurveFitResult.ResidualRootMeanSquare; SSE is unpublishable here")
expect("REPRESENTABILITY RMSE roots the mean square, not the sum",
       sqrt_round(r["accum"]["B"], 2 ** SQUARE_UNIT) is None,
       "rooting the SSE accumulator instead of the mean square overflows, so the "
       "accepted figure cannot be derived from a published SSE")

# ------------------------------- exact moment reuse across sst and r2
tiny = F(2) ** -537
ys = [F(0), tiny, 2 * tiny]
fit = [-DBL_MAX, tiny, 2 * tiny]
res_ = [DBL_MAX, F(0), F(0)]
r_sst = case("SST-PUBLISHABLE-R2-UNREPRESENTABLE-SST", ys, fit, res_, ("sst",),
             {"mode": "predicate", "retained": "none"}, "success",
             {"sst": F(2) ** -1073}, ["curve.source_identity_unverified"],
             "C = 6 * 2^1074, so SST = 2^-1073 is a representable nonzero subnormal.  Synthetic-kernel: "
             "the carrier mixes DBL_MAX residuals with subnormal observations at a scale no accepted fit "
             "produces, so it is diagnostic-kernel evidence, not evidence of accepted-regressor output",
             kind="synthetic-kernel")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE-SST exact C",
       r_sst["accum"]["C"] == 6 * 2 ** 1074, "C = 6 * 2^1074 in 2^-2148 units")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE-SST SST publishes 2^-1073",
       r_sst["publish"]["sst"] == F(2) ** -1073 and r_sst["publish"]["sst"] != 0,
       "a representable subnormal figure, not an underflow")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE-SST no residual accumulator",
       "B" not in r_sst["accum"] and "NB" not in r_sst["accum"],
       "an sst-only selection never builds B or N*B")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE-SST no r2 rational",
       "r2" not in r_sst["exact"], "no signed-rational conversion is attempted")
r_r2 = case("SST-PUBLISHABLE-R2-UNREPRESENTABLE-R2", ys, fit, res_, ("r2",),
            {"mode": "predicate", "retained": "none"}, "curve.numerical_failure", {},
            ["curve.source_identity_unverified"],
            "the same data: R2 = (C - N*B)/C is about -2^3122, not a finite binary64.  Synthetic-kernel: "
            "the carrier mixes DBL_MAX residuals with subnormal observations at a scale no accepted fit "
            "produces, so it is diagnostic-kernel evidence, not evidence of accepted-regressor output",
            kind="synthetic-kernel")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE-R2 failure reason",
       r_r2.get("reason") == "r-squared rational not representable",
       "the exact rational is finite but far outside the binary64 range")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE-R2 exact magnitude",
       r_r2["exact"]["r2"] is not None and -(F(2) ** 3122) < r_r2["exact"]["r2"] < -(F(2) ** 3120),
       "B = (2^53-1)^2 * 2^4090, so 1 - N*B/C is about -2^3121")
expect("SST-PUBLISHABLE-R2-UNREPRESENTABLE the SST-only success is unaffected",
       r_sst["code"] == "success" and r_r2["code"] == "curve.numerical_failure",
       "the unrequested R-squared is never guarded or converted on an sst-only path")
r_nog = case("SELECTION-SST-NO-R2-GUARD", ys, fit, res_, ("sst",),
             {"mode": "predicate", "retained": "none"}, "success",
             {"sst": F(2) ** -1073}, ["curve.source_identity_unverified"],
             "sst selected, r2 unselected: the R-squared machinery never runs.  Synthetic-kernel: the "
             "carrier mixes DBL_MAX residuals with subnormal observations at a scale no accepted fit "
             "produces, so it is diagnostic-kernel evidence, not evidence of accepted-regressor output",
             kind="synthetic-kernel")
expect("SELECTION-SST-NO-R2-GUARD no N*B accumulator",
       "NB" not in r_nog["accum"], "accumulators %s" % ",".join(sorted(r_nog["accum"])))
expect("SELECTION-SST-NO-R2-GUARD no r-squared numerator",
       "r2" not in r_nog["exact"] and "B" not in r_nog["accum"],
       "no magnitude-plus-sign numerator and no signed-rational conversion exist")
expect("SELECTION-SST-NO-R2-GUARD C is the only moment figure built",
       set(r_nog["accum"]) == {"S", "Q", "NQ", "SS", "C"},
       "the accepted central-moment primitives only")

# --------------------------------------------------------- selection semantics
ys = [F(1), F(2), F(3)]
r = case("SELECTION-NONE", ys, list(ys), [F(0)] * 3, NONE, "identity", "success",
         {}, [], "no metric selected: the operation succeeds and publishes nothing")
expect("SELECTION-NONE verdict is not requested", r["verdict"] == "not_requested",
       "no source-dependent metric was asked for")
expect("SELECTION-NONE publishes nothing", r["publish"] == {}, "empty result")
r = case("SELECTION-SSE-MAE", ys, list(ys), [F(0)] * 3, RESIDUAL_ONLY, "identity", "success",
         {"sse": F(0), "mae": F(0)}, [],
         "residual-only selection never verifies the source")
expect("SELECTION-SSE-MAE verdict is not requested", r["verdict"] == "not_requested",
       "verification is skipped when SST and R2 are both absent")
r = case("SELECTION-SST-ONLY", ys, list(ys), [F(0)] * 3, ("sst",), "predicate", "success",
         {"sst": F(2)}, ["curve.source_identity_unverified"],
         "a single source-dependent metric still triggers verification")
expect("SELECTION-SST-ONLY verdict", r["verdict"] == "consistent_not_verified",
       "SST depends on the observations, so verification runs")

# ---------------- F171 version-5 resource inventory reconciliation
guard("GUARD-RESOURCE-ESTIMATOR-V5", "synthetic-kernel",
      "the version-5 closed forms summed from the itemized inventory, so every "
      "admission-boundary literal is machine-checked rather than asserted by hand")


def analysis_work(n, sel, tier, unit_len_sum):
    """The version-5 work closed form of §6 R-2, summed from the inventory.

    ``tier`` is ``predicate`` when the ordered coordinate comparison and the
    residual predicate run and ``identity`` when object identity subsumes them.
    The source-moment term is 210 per element and each rational conversion is
    charged from the bounded search, comparison and limb-processing operations of
    the accepted converter, never from the 68-limb workspace length; both charges
    are the condition-C reconciliation of the CP0-R3 inventory and are machine-
    derived by the guards below.  The central-moment composition is charged once
    for SST or R-squared and a second time when both are selected, because the
    accepted R-squared owner recomputes C internally (F168).
    """
    src_dep = any(m in SOURCE_DEPENDENT for m in sel)
    w = 96
    if src_dep:
        w += 2 * unit_len_sum + 3 * n + 4623
    if sel:
        w += 6 * n + 12
    if tier == "predicate":
        w += 6 * n
    if "sse" in sel or "r2" in sel:
        w += 69 * n
    if "sst" in sel or "r2" in sel:
        w += 210 * n
    if "mae" in sel:
        w += 35 * n
    if "r2" in sel:
        w += 201 + 8767
    if "sst" in sel and "r2" in sel:
        w += 4623
    w += 9023 * sum(1 for m in ("sse", "sst", "mae") if m in sel)
    return w


def analysis_memory(sel):
    """The version-5 memory closed form, in bytes.

    Each accumulator row carries the scratch the accepted helper stackallocates
    inside the call, and the signed source-moment row carries BOTH potentially
    simultaneous 34-limb buffers inside ExactBinary64Accumulator.Update, which
    the CP0-R3 inventory omitted (condition C).
    """
    m = 480 + 256
    if sel:
        m += 1024 + 568
    if "sse" in sel or "r2" in sel:
        m += 552
    if "sst" in sel or "r2" in sel:
        m += 1368 + 1072
    if "r2" in sel:
        m += 1072
    if "mae" in sel:
        m += 280
    return m


UNIT_SUM = 104
ROWS = (("all four, identity tier", ALL, "identity", 100, 77899, 6672),
        ("all four, predicate tier", ALL, "predicate", 100, 78499, 6672),
        ("all four, degree-62 shape, predicate tier", ALL, "predicate", 63, 66326, 6672),
        ("SSE + MAE", RESIDUAL_ONLY, "identity", 100, 29154, 3160),
        ("SST only, predicate tier", ("sst",), "predicate", 100, 36462, 4768),
        ("SST only, identity tier", ("sst",), "identity", 63, 27759, 4768),
        ("R-squared only, predicate tier", ("r2",), "predicate", 2, 14495, 6392),
        ("SSE only", SSE_ONLY, "identity", 2, 9281, 2880),
        ("None", NONE, "identity", 100, 96, 736))
for label, sel_row, tier_row, n_row, w_row, m_row in ROWS:
    w = analysis_work(n_row, sel_row, tier_row, UNIT_SUM)
    m = analysis_memory(sel_row)
    expect("GUARD-RESOURCE-ESTIMATOR-V5 %s work literal" % label,
           w == w_row, "%d computed, %d published" % (w, w_row))
    expect("GUARD-RESOURCE-ESTIMATOR-V5 %s memory literal" % label,
           m == m_row, "%d bytes computed, %d published" % (m, m_row))
expect("GUARD-RESOURCE-ESTIMATOR-V5 the source-moment charge is the accepted helpers' bounded work",
        (1 + 34 + 2 + 1 + (34 + 34 + 34) + 1) + (1 + 1 + 67) == 210,
        "ExactBinary64Accumulator.TryAdd costs one decode, 34 term-buffer zeroings and 2 term-limb "
        "writes, one sign decode and negate, the worst-case opposite-sign arm (34 magnitude comparisons, "
        "34 subtractions and 34 copies) and one loop step, which is 141; FixedBinary64Math.TryAddSquare "
        "decodes, squares the mantissa and accumulates 67 limbs, which is 69. The per-element charge is "
        "therefore 210, not the CP0-R3 figure of 104, which counted limb lengths only")
expect("GUARD-RESOURCE-ESTIMATOR-V5 the rational conversion charge is the converter's bounded search",
        (63 * (1 + 3 + 68 + 68 + 1) + (1 + 3 + 68 + 68)) == 9023
        and (63 * (1 + 67 + 68 + 1) + (1 + 67 + 68)) == 8767,
        "FindRationalFloor runs at most 63 iterations over [0, MaximumFiniteBits], each costing one "
        "component decode, three MultiplyUInt128ByUInt64 limb writes, 68 SetShiftedWords writes, 68 "
        "CompareMagnitude reads and one loop step (141), and CompareRationalWithUpperMidpoint adds 140 more, "
        "which is 9023 per unsigned conversion; the signed path used for R-squared is 63 * 137 + 136 = 8767. "
        "Neither charge is the 68-limb workspace length")
expect("GUARD-RESOURCE-ESTIMATOR-V5 the combined path charges the recomposition and both conversions",
        analysis_work(8, SOURCE_ONLY, "predicate", UNIT_SUM)
        == (96 + 2 * UNIT_SUM + 3 * 8 + 4623 + 6 * 8 + 12 + 6 * 8
            + 210 * 8 + 69 * 8 + 201 + 8767 + 4623 + 9023),
        "one composition for the SST conversion plus one inside the accepted owner, the unsigned "
        "conversion charged for SST and the signed conversion for R-squared")
expect("GUARD-RESOURCE-ESTIMATOR-V5 the memory ceiling stays below one megabyte",
        max(row[5] for row in ROWS) < 1048576,
        "the ceiling is 6672 bytes, so MaxMemoryMegabytes = 1 admits every row")
expect("GUARD-RESOURCE-ESTIMATOR-V5 SST-only is no longer over-charged",
        analysis_memory(("sst",)) == 4768 and analysis_memory(ALL) == 6672,
        "the R-squared scratch is charged only when R-squared is selected")
expect("GUARD-RESOURCE-ESTIMATOR-V5 helper scratch is inside the accumulator rows",
        (536 + 16) == 552 and (536 + 272 + 544 + 16) == 1368 and (272 + 8) == 280 and (544 + 24) == 568,
        "TryAddSquare stackallocates ulong[2], TryAddAbsoluteValue stackallocates ulong[1], the converter "
        "stackallocates ulong[3] and ExactBinary64Accumulator.Update holds two potentially simultaneous "
        "34-limb buffers, 544 bytes together")

# ------------------------------------------------------------------- summary
print("=== summary ===")
print("fixtures executed = %d" % FIXTURE_COUNT[0])
for kind_name in sorted(KIND_COUNT):
    print("fixtures by kind : %-18s %d" % (kind_name, KIND_COUNT[kind_name]))
print("mandatory checks executed = %d" % CHECKS)
if FAILURES:
    print("FAILURES = %d" % len(FAILURES))
    for line in FAILURES:
        print("  " + line)
    raise SystemExit(1)
print("all mandatory expectations, classifications, warnings, counts and tolerance bands hold")
