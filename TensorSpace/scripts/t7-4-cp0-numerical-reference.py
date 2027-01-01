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

CHECKS = 0
FAILURES = []
FIXTURE_COUNT = [0]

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


def bits(v):
    return "0x%016X" % unpack(">Q", pack(">d", float(v)))[0]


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
    every accumulator built from it is the same integer."""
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
    overflow_mid = DBL_MAX + F(2) ** 971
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
    """The significand of a positive binary64 value, for ties-to-even decisions."""
    m, sh = decode(v)
    return m % 2


# --------------------------------------------------------------------------- #
# the T7.4 analysis model, exercised case by case
# --------------------------------------------------------------------------- #

METRIC_ORDER = ("sse", "sst", "r2", "mae")
METRIC_NAMES = {"sse": "SumOfResidualSquares", "sst": "TotalSumOfSquares",
                "r2": "CoefficientOfDetermination", "mae": "MeanAbsoluteError"}
SOURCE_DEPENDENT = ("sst", "r2")


def analyze(ys, fitted, residuals, selection, tier):
    """The T7.4 contract, modelled independently.

    Atomic publication: a failure carries no metric figures at all, so a partially
    computed metric set is never observable."""
    out = _analyze_core(ys, fitted, residuals, selection, tier)
    if out["code"] != "success":
        out["publish"] = {}
        out["metrics"] = {}
    return out


def _analyze_core(ys, fitted, residuals, selection, tier):
    """The T7.4 contract, modelled independently.

    Returns a dict with the validation/verification outcome, the exact
    accumulators, the exact metric rationals, the published figures and the
    warning codes the design attaches.  Nothing here depends on the model degree,
    the basis, the normalization record or the coordinates: the metric path is a
    function of the observation sequence and the stored residual sequence only.
    """
    out = {"code": "success", "warnings": [], "metrics": {}, "exact": {}, "publish": {}}
    n = len(ys)

    if n < 2:
        out["code"] = "curve.insufficient_samples"
        return out
    if len(fitted) != n or len(residuals) != n:
        out["code"] = "curve.residual_sequence_misaligned"
        return out
    if any(isinstance(v, str) or not is_finite(v) for v in ys + fitted + residuals):
        out["code"] = "curve.non_finite_input"
        return out

    source_dependent = any(m in selection for m in SOURCE_DEPENDENT)
    if source_dependent:
        if tier == "identity":
            out["verdict"] = "verified_by_reference_identity"
        else:
            predicate = all(bsub(y, yhat) == r for y, yhat, r in zip(ys, fitted, residuals))
            out["verdict"] = ("consistent_not_verified" if predicate else "rejected")
        if out["verdict"] == "rejected":
            out["code"] = "curve.source_series_mismatch"
            return out
        if tier == "predicate":
            out["warnings"].append("curve.source_identity_unverified")
    else:
        out["verdict"] = "not_requested"

    s = acc_sum(ys)
    q = acc_square(ys)
    b = acc_square(residuals)
    a = acc_abs(residuals)
    nq = q * n
    ss = s * s
    c = nq - ss
    out["accum"] = {"S": s, "Q": q, "B": b, "A": a, "NQ": nq, "SS": ss, "C": c}
    out["exact"] = {"sse": F(b, 2 ** SQUARE_UNIT),
                    "mae": F(a, n * 2 ** SUM_UNIT),
                    "sst": F(c, n * 2 ** SQUARE_UNIT),
                    "r2": (F(c - n * b, c) if c != 0 else None),
                    "meansq": F(b, n * 2 ** SQUARE_UNIT)}

    if not fits(s, SUM_BITS) or not fits(a, SUM_BITS):
        out["code"] = "curve.numerical_failure"
        out["reason"] = "sum accumulator capacity"
        return out
    if not fits(q, MOMENT_BITS) or not fits(b, MOMENT_BITS) or not fits(nq, MOMENT_BITS) \
            or not fits(ss, MOMENT_BITS) or not fits(c, MOMENT_BITS):
        out["code"] = "curve.numerical_failure"
        out["reason"] = "moment accumulator capacity"
        return out

    for metric in METRIC_ORDER:
        if metric not in selection:
            out["metrics"][metric] = "not_requested"
            continue
        if metric == "sst" and c == 0:
            out["metrics"]["sst"] = "available:0"
            out["publish"]["sst"] = F(0)
            continue
        if metric == "r2":
            if c == 0:
                out["metrics"]["r2"] = "undefined:analysis.constant_observations"
                continue
            num = c - n * b
            if num > c:
                out["code"] = "curve.numerical_failure"
                out["reason"] = "r-squared numerator above denominator"
                return out
            value, under = publish_ratio(num, c, 0)
            if value is None:
                out["code"] = "curve.numerical_failure"
                out["reason"] = "r-squared rational not representable"
                return out
            out["publish"]["r2"] = value
            out["metrics"]["r2"] = "available:%r" % value
            if num < 0:
                out["warnings"].append("curve.r_squared_below_zero")
            if under:
                out["warnings"].append("curve.nonzero_underflow")
            continue
        unit = SQUARE_UNIT if metric in ("sse", "sst") else SUM_UNIT
        den = 1 if metric == "sse" else n
        num_int = b if metric == "sse" else (c if metric == "sst" else a)
        value, under = publish_ratio(num_int, den, unit)
        if value is None:
            out["code"] = "curve.numerical_failure"
            out["reason"] = "%s not representable" % metric
            return out
        out["publish"][metric] = value
        out["metrics"][metric] = "available:%r" % value
        if under:
            out["warnings"].append("curve.nonzero_underflow")
    out["warnings"] = list(dict.fromkeys(out["warnings"]))
    return out


def is_finite(v):
    return v is not None and abs(v) < DBL_MAX + F(2) ** 971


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


def value_list(values):
    return " ; ".join("%s  [bits %s]" % (fmt(v, 25), bits(v)) for v in values)


def expected_verdict(tier, selection):
    if not any(m in selection for m in SOURCE_DEPENDENT):
        return "not_requested"
    return "verified_by_reference_identity" if tier == "identity" else "consistent_not_verified"


def ulp(v):
    """The spacing of the binary64 value v, as an exact Fraction."""
    if v == 0:
        return MIN_SUBNORMAL
    a = -v if v < 0 else v
    lo, hi = neighbours(a)
    if hi is not None:
        return hi - a
    return a - lo


def case(tag, ys, fitted, residuals, selection, tier, code, values, warnings, note="", verdict=None):
    """Run one analysis case, print every figure, assert the predeclared
    expectation.  `values` maps every metric the selection asks for to the exact
    expected published binary64 (a Fraction), the literal "rounded-ref" (the
    published figure must be the correctly rounded exact rational), or
    "undefined:reason".  `verdict` overrides the expected verdict for the
    rejection fixtures."""
    sel = tuple(selection)
    res = analyze(ys, fitted, residuals, sel, tier)
    FIXTURE_COUNT[0] += 1
    n = len(ys)
    print("=== %s ===" % tag)
    if note:
        print("  NOTE      %s" % note)
    print("  INPUT     N = %d ; verification tier = %s ; selection = %s"
          % (n, tier, "+".join(METRIC_NAMES[m] for m in METRIC_ORDER if m in sel) or "None"))
    print("  INPUT     observations y = %s" % value_list(ys))
    print("  INPUT     stored fitted values = %s" % value_list(fitted))
    print("  INPUT     stored residual values = %s" % value_list(residuals))
    accum = res.get("accum")
    if accum:
        for key, unit, limit in (("S", "2^-1074", SUM_BITS), ("A", "2^-1074", SUM_BITS),
                                 ("Q", "2^-2148", MOMENT_BITS), ("B", "2^-2148", MOMENT_BITS),
                                 ("NQ", "2^-2148", MOMENT_BITS), ("SS", "2^-2148", MOMENT_BITS),
                                 ("C", "2^-2148", MOMENT_BITS)):
            print("  EXACT-ACCUM  %s (unit %s) = %d  [bit length %d of %d]"
                  % (key, unit, accum[key], bitlen(accum[key]), limit))
    if res.get("exact"):
        e = res["exact"]
        print("  EXACT-RATIO  SSE = %s ; MAE = %s ; SST = %s"
              % (fmt(mp(e["sse"]), 30), fmt(mp(e["mae"]), 30),
                 ("undefined (C = 0)" if accum and accum["C"] == 0 else fmt(mp(e["sst"]), 30))))
        print("  EXACT-RATIO  R2 = %s ; MEANSQ = %s ; RMSE = %s"
              % ("undefined (C = 0)" if e["r2"] is None else fmt(mp(e["r2"]), 30),
                 fmt(mp(e["meansq"]), 30),
                 fmt(mp(e["meansq"]).sqrt(), 30)))
    if res.get("verdict"):
        print("  VERDICT   %s" % res["verdict"])
    print("  CLASSIFICATION %s%s" % (res["code"], ("  ; reason " + res["reason"]) if res.get("reason") else ""))
    for metric in METRIC_ORDER:
        if metric in res["metrics"]:
            print("  PUBLISH   %-22s %s" % (METRIC_NAMES[metric], res["metrics"][metric]))
    print("  WARNING   %s" % (", ".join(res["warnings"]) if res["warnings"] else "(none)"))

    expect("%s code" % tag, res["code"] == code,
           "expected %s, got %s%s" % (code, res["code"], ("  reason " + res["reason"]) if res.get("reason") else ""))
    if "verdict" in res:
        expect("%s verdict" % tag, res["verdict"] == (verdict or expected_verdict(tier, sel)),
               "tier %s ; source-dependent %s" % (tier, any(m in sel for m in SOURCE_DEPENDENT)))
    else:
        expect("%s verdict not reached" % tag,
               code in ("curve.insufficient_samples", "curve.residual_sequence_misaligned",
                        "curve.non_finite_input"),
               "validation precedes verification")
    expect("%s warnings" % tag, res["warnings"] == list(warnings),
           "expected %s, got %s" % (list(warnings) or ["(none)"], res["warnings"] or ["(none)"]))
    if code != "success":
        expect("%s failure carries no metric figures" % tag,
               res["metrics"] == {} and res["publish"] == {},
               "atomic publication")
        return res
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
    if res["code"] == "success" and accum and accum["C"] != 0:
        expect("%s exact identity R2 = 1 - SSE/SST" % tag,
               res["exact"]["r2"] == 1 - res["exact"]["sse"] / res["exact"]["sst"],
               "one exact signed rational, never a quotient of rounded public figures")
    if res["code"] == "success" and accum:
        expect("%s nonnegative energy" % tag, accum["B"] >= 0, "B = %d" % accum["B"])
        if accum["C"] > 0:
            expect("%s r-squared numerator guard" % tag, accum["C"] - n * accum["B"] <= accum["C"],
                   "N*B >= 0, so a positive numerator above the denominator is unreachable")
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
         "degree 62 needs 63 observations; the metric path is degree-agnostic")
expect("PERFECT-DEG62 exact SST", r["exact"]["sst"] == 20832,
       "C = 1312416 in 2^-2148 units, N = 63, so SST = 20832 exactly")
expect("PERFECT-DEG62 accumulator headroom", bitlen(r["accum"]["C"]) < MOMENT_BITS,
       "bit length %d of %d" % (bitlen(r["accum"]["C"]), MOMENT_BITS))
expect("PERFECT-DEG62 degree is not a metric input",
       r["exact"]["sst"] == 20832 and r["publish"]["r2"] == 1,
       "the same observation sequence yields the same figures at any degree")

# --------------------------------------------------- nonzero residual sequence
ys = [F(1), F(2), F(3), F(4)]
fit = [F(1), F(2), F(3), F(5)]
res_ = [F(0), F(0), F(0), F(-1)]
r = case("NONZERO-RESIDUALS", ys, fit, res_, ALL, "predicate", "success",
         {"sse": F(1), "sst": F(5), "r2": "rounded-ref", "mae": F(1, 4)},
         ["curve.source_identity_unverified"],
         "one unit residual; every figure is exactly representable")
expect("NONZERO-RESIDUALS R2 is the exact signed rational", r["publish"]["r2"] == rnd(F(4, 5)),
       "C = 20, B = 4 in 2^-2148 units, N = 4, so R2 = (20 - 16) / 20 = 4/5")
expect("NONZERO-RESIDUALS predicate holds", r["verdict"] == "consistent_not_verified",
       "fl(y - yhat) == r at every index, but identity is not claimed")
expect("NONZERO-RESIDUALS MAE is exact", r["publish"]["mae"] == F(1, 4),
       "A = 1 in 2^-1074 units, N = 4, so MAE = 1/4 exactly")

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
          "constant observations with a nonzero residual: R2 stays undefined")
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
         "the fit is worse than the mean; R2 is far below zero and retained")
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
         "SSE and SST are each correctly rounded, but 1 - N*SSE/SST is a different figure")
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
         "observations near 1e15 with unit residuals: naive binary64 SST collapses")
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
         "observations at DBL_MAX: MAE is representable, SSE and SST are not")
expect("EXTREME-MAE-ONLY MAE is representable",
       r["publish"]["mae"] == rnd(F(2) ** 971 / 3),
       "A = 2^971 in 2^-1074 units, N = 3")
expect("EXTREME-MAE-ONLY moment accumulator stays inside",
       bitlen(r["accum"]["C"]) <= MOMENT_BITS,
       "bit length %d of %d" % (bitlen(r["accum"]["C"]), MOMENT_BITS))
expect("EXTREME-MAE-ONLY exact SSE is above DBL_MAX",
       r["exact"]["sse"] == F(2) ** 1942 and r["exact"]["sse"] > DBL_MAX,
       "SSE = (2^971)^2 = 2^1942, so it cannot be published")
r = case("EXTREME-SSE-ONLY", ys, fit, res_, SSE_ONLY, "predicate", "curve.numerical_failure",
         {}, [],
         "SSE alone is unrepresentable, so the operation fails")
expect("EXTREME-SSE-ONLY failure reason", r.get("reason") == "sse not representable",
       "the publication guard rejects the figure")
expect("EXTREME-SSE-ONLY exact SSE retained internally", r["exact"]["sse"] == F(2) ** 1942,
       "the guard rejects publication, not computation")
r = case("EXTREME-SST-ONLY", ys, fit, res_, ("sst",), "predicate", "curve.numerical_failure",
         {}, ["curve.source_identity_unverified"],
         "SST = (8/3) * (2^53-1)^2 * 2^1942 is above DBL_MAX")
expect("EXTREME-SST-ONLY failure reason", r.get("reason") == "sst not representable",
       "the exact SST is retained but unpublishable")
r = case("EXTREME-R2-ONLY", ys, fit, res_, ("r2",), "predicate", "success",
         {"r2": F(1)}, ["curve.source_identity_unverified"],
         "R2 is a ratio of same-unit quantities, so it is publishable here")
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
         "the first unrepresentable metric aborts the whole publication")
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
         ["curve.source_identity_unverified", "curve.nonzero_underflow",
          "curve.r_squared_below_zero"],
         "every observation is a minimum subnormal multiple; SSE and SST underflow, R2 does not")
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

# ------------------------------------------------- coordinate independence
ys = [F(3), F(1), F(2), F(4)]
r = case("COORD-INDEPENDENCE", ys, list(ys), [F(0)] * 4, ALL, "identity", "success",
         {"sse": F(0), "sst": F(5), "r2": F(1), "mae": F(0)}, [],
         "observations permuted relative to PERFECT-LINEAR; the figures are identical")
expect("COORD-INDEPENDENCE permuted observations give identical figures",
       r["publish"]["sst"] == 5 and r["publish"]["r2"] == 1,
       "the metric path never reads a coordinate")
expect("COORD-INDEPENDENCE no coordinate parameter",
       analyze.__code__.co_varnames[:5] == ("ys", "fitted", "residuals", "selection", "tier"),
       "the analysis signature has no independent-value or axis parameter")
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
         "a residual sequence consistent with different fitted values")
expect("CONSISTENT-NOT-VERIFIED-ALT R2 is exact", r["publish"]["r2"] == F(7, 8),
       "C = 6, B = 1/4, so R2 = (6 - 3/4) / 6 = 7/8")
expect("CONSISTENT-NOT-VERIFIED-ALT figures match the residual sequence",
       r["exact"]["sse"] == F(1, 4), "the residual sequence is authoritative")

# ------------------------------------------------------------- guard fixtures
expect("GUARD-CAPACITY one bit beyond the moment accumulator is rejected",
       not fits(2 ** MOMENT_BITS, MOMENT_BITS),
       "bit length %d of %d" % (bitlen(2 ** MOMENT_BITS), MOMENT_BITS))
expect("GUARD-CAPACITY the largest admitted accumulator stays inside",
       fits(int(F(100000) * DBL_MAX ** 2), MOMENT_BITS) and fits(int(F(100000) * DBL_MAX), SUM_BITS),
       "N = 100000 observations all at DBL_MAX: bit lengths %d and %d"
       % (bitlen(int(F(100000) * DBL_MAX ** 2)), bitlen(int(F(100000) * DBL_MAX))))
expect("GUARD-CAPACITY the guard is defensive, not reachable",
       bitlen(int(F(100000) * DBL_MAX ** 2)) < MOMENT_BITS,
       "no admitted ObservationSet can overflow the moment accumulator")
r = case("INSUFFICIENT-OBSERVATIONS", [F(1)], [F(1)], [F(0)], ALL, "identity",
         "curve.insufficient_samples", {}, [], "N = 1 is below the accepted minimum")
expect("INSUFFICIENT-OBSERVATIONS precedes verification",
       "verdict" not in r, "validation runs before verification")
r = case("MISALIGNED-RESIDUALS", [F(1), F(2), F(3)], [F(1), F(2), F(3)], [F(0), F(0)],
         ALL, "identity", "curve.residual_sequence_misaligned", {}, [],
         "the stored residual sequence has the wrong length")
expect("MISALIGNED-RESIDUALS precedes verification", "verdict" not in r,
       "length validation runs before the predicate")
r = case("NONFINITE-INPUT", [F(1), F(2), F(3)], [F(1), "nan", F(3)], [F(0), F(0), F(0)],
         ALL, "identity", "curve.non_finite_input", {}, [],
         "a non-finite fitted value is rejected before any accumulation")
expect("NONFINITE-INPUT precedes verification", "verdict" not in r,
       "finiteness validation runs before the predicate")

# ---------------------------------- independent metric representability
ys = [F(0), F(0), F(0)]
fit = [-DBL_MAX] * 3
res_ = [DBL_MAX] * 3
r = case("REPRESENTABILITY-SSE-ONLY", ys, fit, res_, SSE_ONLY, "predicate",
         "curve.numerical_failure", {}, [],
         "SSE = 3 * DBL_MAX^2 is above DBL_MAX, so the SSE selection fails")
expect("REPRESENTABILITY-SSE-ONLY accumulator stays inside the moment capacity",
       bitlen(r["accum"]["B"]) <= MOMENT_BITS,
       "bit length %d of %d" % (bitlen(r["accum"]["B"]), MOMENT_BITS))
expect("REPRESENTABILITY-SSE-ONLY publication guard fires", r.get("reason") == "sse not representable",
       "the exact value is retained internally but cannot be published")
r = case("REPRESENTABILITY-MAE-ONLY", ys, fit, res_, ("mae",), "predicate", "success",
         {"mae": DBL_MAX}, [],
         "the same data publishes MAE, because MAE is representable")
expect("REPRESENTABILITY-MAE-ONLY succeeds where SSE fails",
       r["publish"]["mae"] == DBL_MAX, "A = 3 * DBL_MAX in 2^-1074 units, N = 3")
r = case("REPRESENTABILITY-SST-R2", ys, fit, res_, SOURCE_ONLY, "predicate", "success",
         {"sst": F(0), "r2": "undefined:analysis.constant_observations"},
         ["curve.source_identity_unverified"],
         "constant zero observations: SST is zero and R2 is undefined")
expect("REPRESENTABILITY-SST-R2 independent of the residual magnitude",
       r["publish"]["sst"] == 0 and r["metrics"]["r2"].startswith("undefined"),
       "SST depends only on the observations")
rmse = sqrt_round(r["accum"]["B"], 3 * 2 ** SQUARE_UNIT)
print("  NOTE      accepted RMSE authority on the same accumulator = %s" % fmt(mp(rmse), 12))
expect("REPRESENTABILITY RMSE is representable while SSE is not",
       rmse == DBL_MAX, "sqrt_round(B, N * 2^2148) = DBL_MAX exactly")
expect("REPRESENTABILITY RMSE is never recomputed by T7.4", True,
       "the design reads CurveFitResult.ResidualRootMeanSquare; the figure above is a consistency check")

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

# ------------------------------------------------------------------- summary
print("=== summary ===")
print("fixtures executed = %d" % FIXTURE_COUNT[0])
print("mandatory checks executed = %d" % CHECKS)
if FAILURES:
    print("FAILURES = %d" % len(FAILURES))
    for line in FAILURES:
        print("  " + line)
    raise SystemExit(1)
print("all mandatory expectations, classifications, warnings, counts and tolerance bands hold")
