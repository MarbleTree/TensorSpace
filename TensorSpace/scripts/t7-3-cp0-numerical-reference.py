"""T7.3-CP0-R2 independent numerical reference generator.

Planning artefact only.  It has NO dependency on any TensorSpace production
engine: every quantity is recomputed here from the published contract formulas
and from independently written binary64 operation models.  Nothing in this file
calls, mirrors-by-copy, or reuses a TensorSpace source file, so the production
evaluator is never used as its own numerical oracle.

Dependencies (standard library plus one pure-python package; the library itself
gains no new runtime dependency):
  * CPython 3.12 (the interpreter the artefact is run with; printed below)
  * fractions  (standard library)
  * mpmath     (version printed below)

Figure labels:
  EXACT-PHYSICAL   an arbitrary-precision rational statement over the exact
                   binary64 inputs, at the EXACT normalized coordinate
                   z = (x - x0) / s
  EXACT-NORM       the same series evaluated at the ROUNDED normalized
                   coordinate zhat = rnd(rnd(x - x0) / s), i.e. the figure the
                   design actually aims at once normalization has rounded z
  ROUNDED-REF      the correctly rounded binary64 of EXACT-PHYSICAL: the ideal
                   published figure, asserted only where the design claims it
  BINARY64         the design's recurrence chain with every binary64 operation
                   simulated exactly (exact rational operands, one correctly
                   rounded step per operation, no float() intermediate)
  REFERENCE        an independent high-precision (mpmath, MP digits) cross-check
  MEASURED         a decimal shortened from a 60-significant-digit evaluation

Required reference-generator environment (F156):
  * CPython 3 (the artefact prints the interpreter version it actually ran with);
    no float() arithmetic is used anywhere in the numeric path, so the figures do
    not depend on the host FPU, on the platform or on the locale
  * mpmath, pure python (version printed below), with mp.dps = MP = 60 significant
    digits, which is far above every printed figure and above every tolerance band
  * no other dependency, no network, no clock, no locale and no filesystem access:
    the output is deterministic and byte-reproducible for one interpreter/library
    version pair, and the committed output below was produced by exactly this file
  * run: python t7-3-cp0-numerical-reference.py > t7-3-cp0-numerical-reference-output.txt
    (redirect with a byte-preserving shell; the process exit status is 0 only when
    every mandatory check holds, and is 1 otherwise)

R1 changes relative to the submitted CP0 generator:
  * every fixture declares a mandatory expectation and every expectation is an
    executable check; any failed check makes the generator exit nonzero (F153)
  * exact-physical references are separated from references at the rounded
    normalized coordinate (F153)
  * the exponent-aware scaling design replaces the withdrawn k-fold quotient
    claim, and the k-fold quotient is swept to exhibit the losses it causes (F150)
  * the overflow-aware normalization fallback is modelled and exercised (F151)
  * batch fixtures are value-only; derivative failures are independent scalar
    fixtures (F153)
  * the derivative estimate inventory is reconciled with its closed form (F152)

R2 changes relative to the R1 generator:
  * the derivative prescale shift is bounded by the exponents of the recurrence
    PRODUCTS (t_i = ilogb(d[i]) + i * ilogb(zhat)) rather than by the coefficient
    exponents alone, so prescaling cannot introduce an avoidable recurrence
    overflow or an avoidable nonzero-product-rounds-to-zero event (F154)
  * a bounded unscaled retry (exactly one extra attempt) is modelled and used
    whenever the prescaled attempt fails, and the SUBMITTED R1 prescale outcome
    is printed beside the R2 outcome for every derivative witness (F154)
  * a product of two nonzero operands that rounds to zero is detected and
    reported as an explicitly classified intermediate underflow carrying
    curve.nonzero_underflow, never as a published exact zero (F154)
  * every successful numerical fixture is asserted inside its declared tolerance
    band; exact equality is asserted only where the design claims it (F156)
  * the subnormal tolerance statement is restated as an absolute band of half the
    smallest positive binary64 value, i.e. the rounding boundary of zero (F156)
  * the derivative recovery path is charged in the resource inventory, the scalar
    extrapolation estimates are stated explicitly, and the public admission
    boundaries are restated as admit-at-W / reject-at-(W-1) with a minimum-valid
    memory admission replacing any zero-megabyte rejection claim (F155)

Arithmetic discipline: every value is either an exact Fraction (a binary64 value,
or an exact rational of one) or an mpmath.mpf at MP digits, and the two are never
combined implicitly - mp() is the only bridge, and it refuses float operands.
Fraction -> mpmath conversion always goes through numerator/denominator;
mpmath.mpf(Fraction) is never used because it silently falls back to a float.
"""

import sys

import mpmath
from fractions import Fraction as F
from struct import pack, unpack
import math

MP = 60
mpmath.mp.dps = MP

MACHINE_EPSILON = F(2) ** -52
TAU_FACTOR = F(2) ** -45
DBL_MAX = F(2) ** 1024 - F(2) ** 971
MIN_SUBNORMAL = F(2) ** -1074
DBL_MIN_NORMAL = F(2) ** -1022
MAX_EXPONENT = 1023
MIN_SUBNORMAL_EXPONENT = -1074
MIN_NORMAL_EXPONENT = -1022
EPS = MIN_SUBNORMAL          # the binary64 value written as double.Epsilon

CHECKS = 0
FAILURES = []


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
    e = a.numerator.bit_length() - a.denominator.bit_length() - 1
    while F(2) ** e > a:
        e -= 1
    while F(2) ** (e + 1) <= a:
        e += 1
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


def ilogb_exact(fr):
    """Math.ILogB of a finite non-zero value, from exact integer arithmetic."""
    a = -fr if fr < 0 else fr
    e = a.numerator.bit_length() - a.denominator.bit_length() - 1
    while F(2) ** e > a:
        e -= 1
    while F(2) ** (e + 1) <= a:
        e += 1
    return e


def scaleb(fr, exponent):
    """Math.ScaleB of an exact value: the correctly rounded binary64 of value*2^exponent."""
    return rnd(fr * (F(2) ** exponent if exponent >= 0 else F(1, 2 ** -exponent)))


def try_rq(scale, coefficient, divisor):
    """Faithful model of the accepted curve-local TryRescaleProductQuotient
    (T7-NUMERICAL-SPEC section 4c, D-23): a mantissa product/quotient with an
    exponent split, so no intermediate overflows, renormalised, then ScaleB.
    Returns (accepted, published value); the accepted rule admits an exactly
    zero coefficient with result 0 and rejects a NONZERO result that
    reconstructed to 0 or a non-finite value."""
    if not (0 < divisor and scale >= 0):
        return False, None
    if scale == 0 or coefficient == 0:
        return True, F(0)
    sign = -1 if coefficient < 0 else 1
    a = -coefficient if sign < 0 else coefficient
    se, ce, de = ilogb_exact(scale), ilogb_exact(a), ilogb_exact(divisor)
    sm = scaleb(scale, -se)
    cm = scaleb(a, -ce)
    dm = scaleb(divisor, -de)
    mantissa = bdiv(bmul(sm, cm), dm)
    exponent = se + ce - de
    while mantissa is not None and mantissa >= 2:
        mantissa = bmul(mantissa, F(1, 2))
        exponent += 1
    while mantissa is not None and mantissa < 1:
        mantissa = bmul(mantissa, 2)
        exponent -= 1
    if mantissa is None:
        return False, None
    result = scaleb(sign * mantissa, exponent)
    return result is not None and result != 0, result


# --------------------------------------------------------------------------- #
# independently written models of the accepted evaluation recurrences
# --------------------------------------------------------------------------- #

def eval_linear(intercept, slope, z):
    """Model of the accepted degree-one evaluation specialization."""
    if slope == 0:
        return intercept
    product = bmul(slope, z)
    if product is None:
        return None
    total = badd(intercept, product)
    if total is None:
        return None
    correction = badd(bsub(intercept, total), product)
    return badd(total, correction)


def eval_polynomial(coef, z):
    """Model of the accepted compensated Horner recurrence (ascending coefficients)."""
    degree = len(coef) - 1
    accumulator = coef[degree]
    for column in range(degree - 1, -1, -1):
        product = bmul(accumulator, z)
        if product is None:
            return None
        total = badd(coef[column], product)
        if total is None:
            return None
        correction = badd(bsub(coef[column], total), product)
        accumulator = badd(total, correction)
        if accumulator is None:
            return None
    return accumulator


def eval_basis(coef, z):
    """Model of the accepted dispatch: the degree-one specialization is selected
    exactly when the coefficient sequence has length two."""
    if len(coef) == 2:
        return eval_linear(coef[0], coef[1], z)
    return eval_polynomial(coef, z)


def normalize(x, center, scale):
    """Model of the ACCEPTED normalization: binary64 subtraction then binary64
    division.  Returns None when either step is not representable."""
    delta = bsub(x, center)
    if delta is None:
        return None
    return bdiv(delta, scale)


def normalize_overflow_aware(x, center, scale):
    """Model of the R1 overflow-aware normalization fallback (extrapolation only).

    The accepted two-step normalization is not replaced; this routine is reached
    only when rnd(x - CenterX) is not representable and the caller has explicitly
    allowed extrapolation.  Both operands are multiplied by the SAME exact power
    of two (which is exact for finite binary64 operands of this magnitude), the
    scaled difference is formed, and the factor is folded into the exponent
    bookkeeping of a single overflow-aware quotient, so the difference itself is
    never materialized at its true magnitude.  t = 1 always suffices because the
    difference of two binary64 values is bounded by 2 * DBL_MAX."""
    for t in (1, 2):
        xs = scaleb(x, -t)
        cs = scaleb(center, -t)
        if xs is None or cs is None:
            continue
        if xs * (2 ** t) != x or cs * (2 ** t) != center:
            continue                      # the rescale must be exact
        delta = bsub(xs, cs)
        if delta is None:
            continue
        ok, quotient, _ = scale_power(delta, scale, 1, -t)
        if ok:
            return quotient
    return None


def derivative_coefficients(coef, order):
    """The derivative coefficient sequence in the normalized coordinate.

    d[i] = rnd(?[i + order] * (i + order)! / i!) for i = 0 .. p - 1 - order, the
    integer factor computed in exact integer arithmetic and applied with a single
    rounding.  Returns (sequence, structural_zero, failed)."""
    p = len(coef)
    if not any(coef[j] != 0 for j in range(order, p)):
        return None, True, False
    seq = []
    for index in range(0, p - order):
        column = index + order
        factor = F(math.factorial(column) // math.factorial(index))
        value = bmul(coef[column], factor)
        if value is None:
            return None, False, True
        seq.append(value)
    return seq, False, False


def prescale_sequence(seq):
    """The R1 derivative prescale: multiply the whole derivative coefficient
    sequence by one exact power of two so its smallest nonzero coefficient is
    normal, which keeps the accepted recurrence from rounding a nonzero
    intermediate to zero.  The shift is bounded so no coefficient overflows; when
    the exponent span is too wide the prescale is partial and the accepted
    finiteness checks still apply.  Returns (sequence, shift)."""
    exponents = [ilogb_exact(v) for v in seq if v != 0]
    if not exponents:
        return seq, 0
    needed = MIN_NORMAL_EXPONENT - min(exponents)
    allowed = MAX_EXPONENT - max(exponents)
    shift = min(needed, allowed)
    if shift <= 0:
        return seq, 0
    scaled = [v * F(2) ** shift for v in seq]
    for v in scaled:
        if rnd(v) != v:
            return seq, 0
    return scaled, shift


def prescale_shift_r1(seq):
    """The shift the SUBMITTED R1 prescale chooses: it only makes the smallest
    COEFFICIENT normal.  Kept to exhibit, per witness, the two avoidable failures
    this rule introduces (F154)."""
    exponents = [ilogb_exact(v) for v in seq if v != 0]
    if not exponents:
        return 0
    return max(0, min(MIN_NORMAL_EXPONENT - min(exponents), MAX_EXPONENT - max(exponents)))


def prescale_window_r2(seq, z):
    """The bounded prescale window (shift_min, shift_max) of the R2 rule."""
    if z == 0:
        terms = [ilogb_exact(v) for v in seq if v != 0]
    else:
        ez = ilogb_exact(z)
        terms = [ilogb_exact(v) + i * ez for i, v in enumerate(seq) if v != 0]
    if not terms:
        return 0, 0
    headroom = 0
    while (1 << headroom) < len(terms):
        headroom += 1
    return max(0, MIN_SUBNORMAL_EXPONENT - min(terms)), MAX_EXPONENT - (max(terms) + headroom)


def prescale_shift_r2(seq, z):
    """The R2 bounded prescale rule.  The shift is chosen from the exponents of
    the recurrence PRODUCTS t_i = ilogb(d[i]) + i * ilogb(zhat) over the nonzero
    terms, not from the coefficient exponents alone:

      shift_min = max(0, MIN_SUBNORMAL_EXPONENT - min(t_i))
      shift_max = MAX_EXPONENT - (max(t_i) + headroom)
      headroom  = ceil(log2(number of terms)), the worst-case growth of a sum

    shift_min keeps every nonzero product away from rounding to zero; shift_max
    keeps every product and every partial sum below DBL_MAX.  The chosen shift is
    the smallest value in [shift_min, shift_max] that also makes the smallest
    product normal when that is allowed, so the prescale stays bounded and is
    never larger than needed.  When shift_min > shift_max no safe prescale exists
    and the shift is zero, i.e. the bounded unscaled path is used."""
    shift_min, shift_max = prescale_window_r2(seq, z)
    if shift_min > shift_max:
        return 0
    if z == 0:
        terms = [ilogb_exact(v) for v in seq if v != 0]
    else:
        ez = ilogb_exact(z)
        terms = [ilogb_exact(v) + i * ez for i, v in enumerate(seq) if v != 0]
    if not terms:
        return 0
    normal_target = max(0, MIN_NORMAL_EXPONENT - min(terms))
    return min(max(shift_min, normal_target), shift_max)


def prescale_apply(seq, shift):
    """Multiply the whole sequence by one exact power of two.  The rescale must be
    exact for every coefficient, otherwise the unscaled sequence is returned."""
    if shift <= 0:
        return list(seq), 0
    scaled = [v * F(2) ** shift for v in seq]
    for v in scaled:
        if rnd(v) != v:
            return list(seq), 0
    return scaled, shift


def eval_basis_tracked(coef, z):
    """The accepted recurrence with intermediate-underflow detection: returns
    (value, underflow), where underflow is True exactly when a product of two
    NONZERO finite operands rounded to zero.  In production that is two
    comparisons at the site of the multiply, and it is what separates a
    structural numerical event from ordinary cancellation-related accuracy loss
    (F154).  The accepted value-evaluation recurrence is not modified: this is
    the same operation sequence as eval_basis."""
    if len(coef) == 2:
        if coef[1] == 0:
            return coef[0], False
        product = bmul(coef[1], z)
        if product is None:
            return None, False
        under = product == 0 and coef[1] != 0 and z != 0
        total = badd(coef[0], product)
        if total is None:
            return None, under
        correction = badd(bsub(coef[0], total), product)
        return badd(total, correction), under
    accumulator = coef[len(coef) - 1]
    under = False
    for column in range(len(coef) - 2, -1, -1):
        product = bmul(accumulator, z)
        if product is None:
            return None, under
        if product == 0 and accumulator != 0 and z != 0:
            under = True
        total = badd(coef[column], product)
        if total is None:
            return None, under
        correction = badd(bsub(coef[column], total), product)
        accumulator = badd(total, correction)
        if accumulator is None:
            return None, under
    return accumulator, under


def scale_power(value, scale, order, exponent_offset=0):
    """The R1 exponent-aware scaling: k mantissa-only divisions by the mantissa of
    ScaleX, integer exponent bookkeeping, and ONE final ScaleB rounding step at the
    target exponent.  1/ScaleX is never formed, ScaleX^2 is never formed, and no
    intermediate is ever rounded at a subnormal exponent.  Returns
    (accepted, published, reason) with reason in zero / overflow / underflow."""
    if value == 0:
        return True, F(0), "zero"
    sign = -1 if value < 0 else 1
    a = -value if value < 0 else value
    e_v = ilogb_exact(a)
    m_v = scaleb(a, -e_v)
    e_s = ilogb_exact(scale)
    m_s = scaleb(scale, -e_s)
    mantissa = m_v
    for _ in range(order):
        mantissa = bdiv(mantissa, m_s)
        if mantissa is None:
            return False, None, "mantissa"
    exponent = e_v - exponent_offset - order * e_s
    result = scaleb(sign * mantissa, exponent)
    if result is None:
        return False, None, "overflow"
    if result == 0:
        return False, None, "underflow"
    return True, result, ""


def derivative_scaled_kfold(value, scale, order):
    """The SUBMITTED CP0 design: the accepted single-quotient helper applied order
    times, (f / s) / s ...  Kept here only to exhibit, by sweep and by witness, the
    representable results this composition loses (F150).  Returns
    (accepted, value, failing step)."""
    current = value
    for step in range(order):
        ok, quotient = try_rq(F(1), current, scale)
        if not ok:
            return False, None, step
        current = quotient
    return True, current, None


def exact_value(coef, z):
    """EXACT sum c[j] z^j over exact rational operands."""
    return sum(coef[j] * z ** j for j in range(len(coef)))


def exact_derivative(coef, order, z):
    """EXACT sum j!/(j-order)! c[j] z^(j-order) over exact rational operands."""
    return sum((F(math.factorial(j) // math.factorial(j - order)) * coef[j]) * z ** (j - order)
               for j in range(order, len(coef)))


def term_sum_derivative(coef, order, z):
    """Sum of the absolute term magnitudes of the normalized derivative series."""
    return sum(abs(F(math.factorial(j) // math.factorial(j - order)) * coef[j]) * abs(z) ** (j - order)
               for j in range(order, len(coef)))


def tau_value(coef, z, exact_result):
    """Predeclared tolerance for a value figure."""
    terms = sum(abs(c) * abs(z) ** j for j, c in enumerate(coef))
    return mp(TAU_FACTOR) * mp(terms) + mp(2) ** -50 * abs(mp(exact_result))


def tau_derivative(coef, order, z, scale, exact_result):
    """Predeclared tolerance for a derivative figure.

    The first term bounds the evaluation recurrence; the second bounds the rounding
    introduced by the scaling step itself.  Engineering tolerance for the fixture,
    not a mathematical guarantee of the production evaluator."""
    terms = term_sum_derivative(coef, order, z)
    return (mp(TAU_FACTOR) * mp(terms) / mp(scale) ** order
            + mp(2) ** -50 * abs(mp(exact_result)))


def band_for(order, coef, z, scale, exact_phys, value):
    """Fixture-specific engineering band around a published figure.

    Subnormal rule: a fixture whose exact figure is subnormal is asserted in units
    of double.Epsilon (absolute), because a subnormal binary64 result carries at
    most one significant bit and no relative statement is meaningful there."""
    if exact_phys == 0:
        return F(0), "exact zero: deviation must be exactly zero"
    if abs(exact_phys) < MIN_SUBNORMAL:
        return MIN_SUBNORMAL / 2, "subnormal rule: half the smallest subnormal unit"
    if order == 0:
        return tau_value(coef, z, exact_phys), "2^-45 sum|term| + 2^-50 |exact|"
    return tau_derivative(coef, order, z, scale, exact_phys), "2^-45 D_k/s^k + 2^-50 |exact|"


def representable(fr):
    """True when an exact rational is a representable finite binary64 value."""
    return rnd(fr) is not None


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


# --------------------------------------------------------------------------- #
# the reference evaluation surface, exercised case by case
# --------------------------------------------------------------------------- #

NONFINITE = ("nan", "+inf", "-inf")


def evaluate_core(coef, center, scale, bounds, x, order, allow):
    """One request through the R1 design, returning every intermediate figure."""
    out = {
        "code": None, "value": None, "warning": None, "extrapolated": False,
        "path": "accepted", "z": None, "seq": None, "shift": 0, "fhat": None,
        "naive": None, "alt_value": None, "alt_note": "", "exact_z": None,
        "exact_norm": None, "exact_phys": None, "rounded_ref": None, "reason": "",
        "attempt": "", "underflow": False, "r1_note": "",
    }
    if x in NONFINITE:
        out["code"] = "curve.invalid_coordinate"
        return out
    if bounds is not None and not (bounds[0] <= x <= bounds[1]):
        out["extrapolated"] = True
        if not allow:
            out["code"] = "curve.extrapolation_not_allowed"
            return out
    out["exact_z"] = (F(x) - F(center)) / F(scale)
    z = normalize(x, center, scale)
    if z is None:
        # F157: the overflow-aware fallback is eligible only when ALL THREE conditions hold - the
        # policy explicitly allows extrapolation, the coordinate is outside the inclusive training
        # interval, and the ACCEPTED subtraction rnd(x - CenterX) is itself nonfinite.  A nonfinite
        # quotient that follows a finite subtraction keeps the accepted numerical-failure behaviour,
        # and an in-domain coordinate is never made eligible merely because extrapolation is allowed.
        if bsub(x, center) is None and out["extrapolated"]:
            z = normalize_overflow_aware(x, center, scale)
        if z is None:
            out["code"] = "curve.numerical_failure"
            out["reason"] = "normalization not representable"
            return out
        out["path"] = "fallback"
    out["z"] = z
    if order == 0:
        out["value"] = eval_basis(coef, z)
        out["exact_norm"] = exact_value(coef, z)
        out["exact_phys"] = exact_value(coef, out["exact_z"])
        out["rounded_ref"] = rnd(out["exact_phys"])
        if out["value"] is None:
            out["code"] = "curve.numerical_failure"
            out["reason"] = "recurrence overflow"
        else:
            out["code"] = "success"
        return out
    seq, structural, failed = derivative_coefficients(coef, order)
    out["seq"] = seq if not structural else []
    if structural:
        out["value"] = F(0)
        out["code"] = "success"
        out["reason"] = "structural zero"
        out["exact_norm"] = F(0)
        out["exact_phys"] = F(0)
        out["rounded_ref"] = F(0)
        return out
    if failed:
        out["code"] = "curve.numerical_failure"
        out["reason"] = "coefficient/index product not representable"
        return out
    shift_r1 = prescale_shift_r1(seq)
    pres_r1, _ = prescale_apply(seq, shift_r1)
    fhat_r1, under_r1 = eval_basis_tracked(pres_r1, z)
    if fhat_r1 is None:
        out["r1_note"] = ("the SUBMITTED R1 prescale shift %d makes the recurrence "
                          "non-finite, so the submitted design fails this request" % shift_r1)
    elif under_r1:
        out["r1_note"] = ("the SUBMITTED R1 prescale shift %d still rounds a nonzero product "
                          "to zero, so the submitted design publishes an exact zero" % shift_r1)
    else:
        out["r1_note"] = "the SUBMITTED R1 prescale shift %d gives recurrence %s" % (
            shift_r1, fmt(mp(fhat_r1), 25))
    window_min, window_max = prescale_window_r2(seq, z)
    shift = prescale_shift_r2(seq, z)
    pres, shift = prescale_apply(seq, shift)
    fhat, under = eval_basis_tracked(pres, z)
    if shift:
        attempt = "prescaled (shift %d)" % shift
    elif window_min > window_max:
        attempt = "unscaled (no safe prescale exists)"
    else:
        attempt = "unscaled (the bounded window allows no positive shift)"
    if fhat is None or under:
        if shift:
            retry, retry_under = eval_basis_tracked(list(seq), z)
            if retry is not None and not retry_under:
                fhat, under = retry, retry_under
                shift, attempt = 0, "bounded unscaled retry"
    out["shift"] = shift
    out["fhat"] = fhat
    out["underflow"] = under
    out["attempt"] = attempt
    out["naive"] = eval_basis(seq, z)
    out["exact_norm"] = exact_derivative(coef, order, z)
    out["exact_phys"] = exact_derivative(coef, order, out["exact_z"]) / F(scale) ** order
    out["rounded_ref"] = rnd(out["exact_phys"])
    if out["naive"] is not None:
        ok_alt, alt, step = derivative_scaled_kfold(out["naive"], scale, order)
        out["alt_note"] = ("k-fold quotient publishes %s" % fmt(alt, 25) if ok_alt
                           else "k-fold quotient rejected at step %d" % step)
    if fhat is None:
        out["code"] = "curve.numerical_failure"
        out["reason"] = "derivative recurrence overflow"
        return out
    if under:
        out["code"] = "curve.numerical_failure"
        out["reason"] = "derivative intermediate underflow"
        out["warning"] = "curve.nonzero_underflow"
        return out
    ok, value, reason = scale_power(fhat, scale, order, shift)
    if not ok:
        out["code"] = "curve.numerical_failure"
        out["reason"] = reason
        if reason == "underflow":
            out["warning"] = "curve.nonzero_underflow"
        return out
    out["value"] = value
    out["code"] = "success"
    return out


def evaluate_one(coef, center, scale, bounds, x, order, allow):
    out = evaluate_core(coef, center, scale, bounds, x, order, allow)
    if out["code"] == "success" and out["extrapolated"]:
        out["warning"] = "curve.extrapolation_evaluated"
    return out


def case(label, coef, center, scale, bounds, x, order, allow, want, note=""):
    """One request.  want declares the mandatory outcome: code, and optionally the
    exact published value, the warning, the normalization path and the reason."""
    print("  CASE      %s" % label)
    if x in NONFINITE:
        print("  INPUT     x = %s (nonfinite)" % x)
    else:
        print("  INPUT     x = %s  [bits %s]" % (fmt(mp(x), 25), bits(x)))
    r = evaluate_one(coef, center, scale, bounds, x, order, allow)
    if bounds is not None and x not in NONFINITE:
        inside = bounds[0] <= x <= bounds[1]
        print("  DOMAIN    x in [%s, %s] = %s ; out-of-domain policy is a comparison only"
              % (fmt(mp(bounds[0]), 22), fmt(mp(bounds[1]), 22), inside))
    if r["exact_z"] is not None:
        print("  EXACT     z = (x - CenterX)/ScaleX = %s" % fmt(mp(r["exact_z"]), 25))
        if r["z"] is not None:
            print("  BINARY64  zhat = rnd(rnd(x - CenterX)/ScaleX) = %s  [bits %s]"
                  % (fmt(mp(r["z"]), 25), bits(r["z"])))
            print("  NORMALIZE path = %s ; normalization rounding |zhat - z| = %s"
                  % (r["path"], fmt(abs(mp(r["z"]) - mp(r["exact_z"])), 12)))
    if r["seq"] is not None and r["seq"]:
        print("  DERIV     d[i] = rnd(c[i+k] (i+k)!/i!) = [%s] ; prescale shift = %d"
              % (", ".join(fmt(mp(v), 25) for v in r["seq"]), r["shift"]))
    if r["fhat"] is not None:
        print("  BINARY64  recurrence result under attempt %s = %s"
              % (r["attempt"], fmt(mp(r["fhat"]), 25)))
        if r["underflow"]:
            print("  UNDERFLOW a nonzero product of the recurrence rounded to zero")
        if r["r1_note"]:
            print("  SUBMITTED %s" % r["r1_note"])
        print("  ALT       the submitted k-fold quotient on the unprescaled recurrence: %s"
              % r["alt_note"])
    if r["exact_norm"] is not None:
        print("  EXACT-NORM fhat^(%d)(zhat)/s^k = %s" % (order, fmt(mp(r["exact_norm"] / F(scale) ** order), 25)))
    if r["exact_phys"] is not None:
        print("  EXACT-PHYSICAL f^(%d)(x) in original units = %s" % (order, fmt(mp(r["exact_phys"]), 25)))
    if r["rounded_ref"] is not None:
        print("  ROUNDED-REF correctly rounded binary64 of EXACT-PHYSICAL = %s" % fmt(mp(r["rounded_ref"]), 25))
    if r["code"] != "success":
        print("  PUBLISH   %s ; no value published, no coordinate clamped" % r["code"])
        if r["reason"]:
            print("  REASON    %s" % r["reason"])
        if r["warning"]:
            print("  WARNING   %s accompanies the failure" % r["warning"])
        print("  PRESERVE  the fitted model and every earlier successful evaluation remain valid")
    else:
        print("  PUBLISH   %s%s" % (fmt(mp(r["value"]), 25),
                                    "  [bits %s]" % bits(r["value"]) if r["value"] is not None else ""))
    for key in ("code", "value", "warning", "path", "reason"):
        if key in want:
            expect("%s %s" % (label, key), r[key] == want[key],
                   "expected %s, got %s" % (str(want[key]), str(r[key])))
    if r["code"] == "success" and r["value"] is not None:
        if "value" in want and want["value"] is not None:
            expect("%s rounded reference" % label, r["value"] == r["rounded_ref"],
                   "published %s, correctly rounded exact %s" % (fmt(r["value"], 25), fmt(r["rounded_ref"], 25)))
        tau, kind = band_for(order, coef, r["z"] if r["z"] is not None else F(0), scale,
                             r["exact_phys"], r["value"])
        deviation = abs(mp(r["value"]) - mp(r["exact_phys"]))
        expect("%s inside declared band" % label, deviation <= tau,
               "deviation %s <= %s (%s)" % (fmt(deviation, 12), fmt(tau, 12), kind))
    if note:
        print("  NOTE      %s" % note)


def model(name, coef, center, scale, bounds, cases, note=""):
    print()
    print("=== %s  degree=%d  p=%d ===" % (name, len(coef) - 1, len(coef)))
    print("  MODEL     CenterX = %s  [bits %s] ; ScaleX = %s  [bits %s]"
          % (fmt(mp(center), 25), bits(center), fmt(mp(scale), 25), bits(scale)))
    print("  MODEL     normalized coefficients (ascending, c[j] multiplies z^j) = [%s]"
          % ", ".join(fmt(mp(v), 25) for v in coef))
    if bounds is not None:
        print("  MODEL     training interval [TrainingXMin, TrainingXMax] = [%s, %s]"
              % (fmt(mp(bounds[0]), 25), fmt(mp(bounds[1]), 25)))
    else:
        print("  MODEL     constructed parameter set: no training-interval claim (fixture-specific)")
    if note:
        print("  NOTE      %s" % note)
    for entry in cases:
        case(entry[0], coef, center, scale, bounds, entry[1], entry[2], entry[3], entry[4])


# --------------------------------------------------------------------------- #
# expectation helpers
# --------------------------------------------------------------------------- #

MISSING = object()


def want_ok(value=MISSING, warning=MISSING, path=MISSING):
    out = {"code": "success"}
    if value is not MISSING:
        out["value"] = value
    if warning is not MISSING:
        out["warning"] = warning
    if path is not MISSING:
        out["path"] = path
    return out


def want_fail(code, reason=MISSING, warning=MISSING, path=MISSING):
    out = {"code": code}
    if reason is not MISSING:
        out["reason"] = reason
    if warning is not MISSING:
        out["warning"] = warning
    if path is not MISSING:
        out["path"] = path
    return out


print("T7.3-CP0-R2 numerical reference output")
print("python  : %s" % sys.version.split()[0])
print("mpmath  : %s" % mpmath.__version__)
print("digits  : %d" % MP)
print("platform  : every figure is produced by exact integer/rational arithmetic and by exact "
      "binary64 operation models, so the output does not depend on the host FPU, the OS or the locale")
print("MachineEpsilon = %s ; 2^-45 = %s ; DBL_MAX = %s ; smallest positive binary64 = %s ; smallest normal = %s"
      % (fmt(mp(MACHINE_EPSILON), 25), fmt(mp(TAU_FACTOR), 25), fmt(mp(DBL_MAX), 25),
         fmt(mp(MIN_SUBNORMAL), 25), fmt(mp(DBL_MIN_NORMAL), 25)))
print("double.Epsilon (the binary64 value the fixtures write as double.Epsilon) = %s" % fmt(mp(EPS), 25))

# --------------------------------------------------------------------------- #
# group 1 - degree ladder, exact-zero derivatives, stationary points
# --------------------------------------------------------------------------- #

model("CONST-DEG0", [F(7)], F(0), F(1), (F(-3), F(3)),
      [("v @ x=0", F(0), 0, False, want_ok(F(7))),
       ("v @ x=2.5", d64("2.5"), 0, False, want_ok(F(7))),
       ("d1 @ x=1", F(1), 1, False, want_ok(F(0))),
       ("d2 @ x=1", F(1), 2, False, want_ok(F(0)))],
      "degree-zero model: every derivative order is the zero polynomial")

model("LIN", [F(3), F(5)], F(2), F(2), (F(0), F(4)),
      [("v @ x = CenterX", F(2), 0, False, want_ok(F(3))),
       ("d1 @ x = CenterX", F(2), 1, False, want_ok(F(5, 2))),
       ("d1 @ x = 0 (left boundary)", F(0), 1, False, want_ok(F(5, 2))),
       ("d1 @ x = 4 (right boundary)", F(4), 1, False, want_ok(F(5, 2))),
       ("d2 @ x = CenterX", F(2), 2, False, want_ok(F(0)))],
      "the second derivative of a degree-one model is structurally zero; the value at "
      "CenterX is c[0] = 3 (F153: the submitted figure 13 evaluated the series at z = 2)")

model("DER1-P1", [F(1), F(-4), F(-4)], F(2), F(2), (F(0), F(4)),
      [("v @ x=2", F(2), 0, False, want_ok(F(1))),
       ("d1 @ x=2", F(2), 1, False, want_ok(F(-2))),
       ("d2 @ x=2", F(2), 2, False, want_ok(F(-2))),
       ("d1 @ x=0", F(0), 1, False, want_ok(F(2))),
       ("d2 @ x=4", F(4), 2, False, want_ok(F(-2)))],
      "the accepted P1 fixture: x=[0,1,2,3,4], y=[1,2,1,-2,-7], degree 2, frozen "
      "expectations f'(2) = -2 and f''(2) = -2")

model("CUBIC-STATIONARY", [F(0), F(-3), F(0), F(1)], F(10), F(4), (F(6), F(14)),
      [("v @ x=14", F(14), 0, False, want_ok(F(-2))),
       ("d1 @ x=14 (z=1)", F(14), 1, False, want_ok(F(0))),
       ("d1 @ x=6 (z=-1)", F(6), 1, False, want_ok(F(0))),
       ("d1 @ x=10 (z=0)", F(10), 1, False, want_ok(F(-3, 4))),
       ("d2 @ x=10", F(10), 2, False, want_ok(F(0))),
       ("d2 @ x=14", F(14), 2, False, want_ok(F(3, 8)))],
      "f(z) = z^3 - 3z: stationary points at z = +/-1, where the first derivative is "
      "exactly zero WITHOUT being structurally zero")

model("DEG62-CEILING", [F(1)] * 63, F(0), F(1), (F(-1), F(1)),
      [("v @ z=1", F(1), 0, False, want_ok(F(63))),
       ("d1 @ z=1", F(1), 1, False, want_ok(F(1953))),
       ("d2 @ z=1", F(1), 2, False, want_ok(F(79422))),
       ("v @ z=-1", F(-1), 0, False, want_ok(F(1))),
       ("d1 @ z=-1", F(-1), 1, False, want_ok(F(-31))),
       ("d2 @ z=-1", F(-1), 2, False, want_ok(F(1922))),
       ("d1 @ z=0.5", d64("0.5"), 1, False, want_ok())],
      "the maximum supported fitted degree (62): every coefficient/index product stays "
      "exact because the factors are small integers and the coefficients are 1")

model("DEG62-ALT", [F(1) if j % 2 == 0 else F(-1) for j in range(63)], F(0), F(1), (F(-1), F(1)),
      [("v @ z=1", F(1), 0, False, want_ok(F(1))),
       ("d1 @ z=1", F(1), 1, False, want_ok(F(31))),
       ("d2 @ z=1", F(1), 2, False, want_ok(F(1922))),
       ("d1 @ z=-1", F(-1), 1, False, want_ok(F(-1953)))],
      "alternating unit coefficients at the ceiling degree: the value series cancels, so "
      "the absolute (term-magnitude) tolerance is used rather than a relative one")

# --------------------------------------------------------------------------- #
# group 2 - non-unit scales, large offsets, the frozen fixtures
# --------------------------------------------------------------------------- #

model("NONUNIT-SCALE-LARGE-OFFSET",
      [d64("1.5"), d64("-2.25"), d64("0.5")], d64("1000000000"), d64("0.00025"),
      (d64("999999999.99875"), d64("1000000000.00125")),
      [("v @ center", d64("1000000000"), 0, False, want_ok(d64("1.5"))),
       ("d1 @ center", d64("1000000000"), 1, False, want_ok()),
       ("d2 @ center", d64("1000000000"), 2, False, want_ok()),
       ("d1 @ right boundary", d64("1000000000.00125"), 1, False, want_ok()),
       ("d2 @ left boundary", d64("999999999.99875"), 2, False, want_ok())],
      "a 1e9 abscissa offset against a 2.5e-4 normalization scale: the subtraction is "
      "exact and the derivative is divided back into original units")

model("SC1", [F(2), F(2) * EPS], EPS, EPS, None,
      [("d1 @ x = CenterX", EPS, 1, False, want_ok(F(2))),
       ("v @ x = CenterX", EPS, 0, False, want_ok(F(2)))],
      "frozen SC1: coefficients [2, 2 * double.Epsilon], ScaleX = double.Epsilon, evaluated "
      "at x = CenterX.  1/ScaleX = +infinity, so a naive reciprocal would fail; the expected "
      "first derivative is EXACTLY 2")

model("ZD1", [F(5), F(0)], F(0), EPS, None,
      [("d1 @ x = 0", F(0), 1, False, want_ok(F(0))),
       ("d1 @ x = ScaleX", EPS, 1, False, want_ok(F(0))),
       ("d1 @ x = -ScaleX", -EPS, 1, False, want_ok(F(0)))],
      "frozen ZD1: coefficients [5, 0], ScaleX = double.Epsilon.  The derivative is "
      "structurally zero, so the published value is EXACTLY 0 and no scaling is attempted")

model("EXT1", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [("v @ x=10, AllowExtrapolation = false", F(10), 0, False,
       want_fail("curve.extrapolation_not_allowed")),
       ("v @ x=10, AllowExtrapolation = true", F(10), 0, True,
       want_ok(F(23), "curve.extrapolation_evaluated")),
       ("d1 @ x=10, AllowExtrapolation = true", F(10), 1, True,
       want_ok(F(2), "curve.extrapolation_evaluated")),
       ("d2 @ x=10, AllowExtrapolation = true", F(10), 2, True,
       want_ok(F(0), "curve.extrapolation_evaluated")),
       ("v @ x=4 (right boundary, in domain)", F(4), 0, False, want_ok(F(11))),
       ("v @ x=0 (left boundary, in domain)", F(0), 0, False, want_ok(F(3)))],
      "frozen EXT1: the L1 model x=[0,1,2,3,4], y=[3,5,7,9,11] at x = 10 outside [0,4]; "
      "expected rejected value and, when allowed, value 23 with the extrapolation warning")

model("OVF1", [F(0), F(1)], F(0), EPS, (F(0), EPS),
      [("v @ x = ScaleX (in domain)", EPS, 0, False, want_ok(F(1))),
       ("d1 @ x = ScaleX (in domain)", EPS, 1, False,
       want_fail("curve.numerical_failure", "overflow")),
       ("d2 @ x = ScaleX (in domain)", EPS, 2, False, want_ok(F(0))),
       ("d1 @ x = 2*ScaleX (extrapolated)", F(2) * EPS, 1, True,
       want_fail("curve.numerical_failure", "overflow"))],
      "frozen OVF1: the smallest positive binary64 as the normalization scale.  The value "
      "evaluation succeeds, the first derivative exceeds DBL_MAX and fails, and the second "
      "derivative is structurally zero and still succeeds")

# --------------------------------------------------------------------------- #
# group 3 - underflow, overflow, cancellation and the R1 witnesses
# --------------------------------------------------------------------------- #

model("UNDERFLOW-QUOTIENT", [F(0), EPS], F(0), F(2), (F(0), F(2)),
      [("v @ x=2", F(2), 0, False, want_ok(EPS)),
       ("d1 @ x=2", F(2), 1, False,
       want_fail("curve.numerical_failure", "underflow", "curve.nonzero_underflow")),
       ("d1 @ x=1", F(1), 1, False,
       want_fail("curve.numerical_failure", "underflow", "curve.nonzero_underflow"))],
      "the smallest positive binary64 divided by 2 is nonzero but not representable as "
      "nonzero: the scaling step rejects it and curve.nonzero_underflow accompanies")

model("UNDERFLOW-DEEP", [F(0), EPS], F(0), F(2) ** 600, (F(0), F(2) ** 600),
      [("v @ x = ScaleX", F(2) ** 600, 0, False, want_ok(EPS)),
       ("d1 @ x = ScaleX", F(2) ** 600, 1, False,
       want_fail("curve.numerical_failure", "underflow", "curve.nonzero_underflow"))],
      "the same shape with a 2^600 scale: the exact quotient is 2^-1674")

model("EXACT-ZERO-CANCELLATION", [F(0), F(1), F(-2), F(1)], F(0), F(1), (F(0), F(1)),
      [("v @ z=1", F(1), 0, False, want_ok(F(0))),
       ("d1 @ z=1", F(1), 1, False, want_ok(F(0))),
       ("d2 @ z=1", F(1), 2, False, want_ok(F(2))),
       ("d1 @ z=0", F(0), 1, False, want_ok(F(1)))],
      "f(z) = z^3 - 2z^2 + z: f'(1) = 0 arises from cancellation, not from a structural "
      "zero, and is still published as exactly 0; f''(1) = 6 - 4 = 2 (F153: the submitted "
      "figure 0 was the second derivative of z^3 - 3z^2 + 2z, not of this series)")

model("DER-COEFF-OVERFLOW", [F(0), F(0), DBL_MAX], F(0), F(1), (F(0), F(1)),
      [("d1 @ z=0", F(0), 1, False,
       want_fail("curve.numerical_failure", "coefficient/index product not representable")),
       ("d2 @ z=0", F(0), 2, False,
       want_fail("curve.numerical_failure", "coefficient/index product not representable"))],
      "an independent scalar derivative-failure fixture: the coefficient/index product "
      "2 * DBL_MAX is not representable, so the request fails before any evaluation")

model("DER-SCALE-ROUNDING", [F(0), F(0), F(0), EPS], F(0), F(19, 8), None,
      [("d2 @ x = 19/16", F(19, 16), 2, False, want_ok(EPS))],
      "F150 mandatory witness: z = 1/2, the normalized second derivative is 3 * epsilon, "
      "the exact physical derivative is (192/361) * epsilon and the correctly rounded "
      "final reference is epsilon.  The submitted k-fold quotient rejects this "
      "representable result; the exponent-aware scaling publishes it")

model("DER-HORNER-UNDERFLOW", [F(0), F(0), EPS], F(0), F(1, 4), None,
      [("d1 @ x = 1/16", F(1, 16), 1, False, want_ok(2 * EPS))],
      "F150 mandatory witness: the accepted recurrence on the unprescaled derivative "
      "sequence rounds the nonzero product 2^-1075 to zero and publishes zero, while the "
      "exact physical derivative is 2 * epsilon.  The prescale policy retains it")

model("DER-PRESCALE-UNDERFLOW", [F(0), F(0), EPS], F(0), F(2) ** -600,
      (-(F(2) ** -600), F(2) ** -600),
      [("d1 @ x = 2^-900 (in domain)", F(2) ** -900, 1, False, want_ok(F(2) ** -773))],
      "F154 mandatory witness: the coordinate is INSIDE the training interval, z = 2^-300, "
      "and the exact physical derivative is 2^-773.  The SUBMITTED prescale shift is 51, "
      "which only makes the smallest coefficient normal, so the recurrence product still "
      "rounds to zero and the submitted design publishes an exact zero.  The R2 rule bounds "
      "the shift from the product exponents and publishes 2^-773")

model("DER-PRESCALE-OVERFLOW", [F(0), EPS, F(2) ** 1019, F(2) ** 1019], F(0), F(1),
      (F(-1), F(1)),
      [("d1 @ x = 1", F(1), 1, False, want_ok(F(5) * F(2) ** 1019))],
      "F154 mandatory witness: the unscaled derivative is finite (5 * 2^1019 plus an epsilon "
      "term that rounds away), but the SUBMITTED prescale shift 3 pushes the accumulated "
      "sum past DBL_MAX and the submitted design fails.  The R2 rule caps the shift by the "
      "product exponents plus the sum headroom and publishes the finite result")

model("DER-RETRY-UNSCALED", [F(0), EPS, F(2) ** 1022], F(0), F(1), (F(-1), F(1)),
      [("d1 @ x = 1", F(1), 1, False, want_ok(F(2) ** 1023))],
      "the exponent span of the derivative sequence exceeds the representable window, so "
      "the bounded rule finds no safe prescale at all and the bounded unscaled path is "
      "used; the representable result is still published rather than failed")

model("NORM-OVF", [F(1), F(1)], -DBL_MAX, F(2), (F(0), F(1)),
      [("v @ x = DBL_MAX, AllowExtrapolation = false", DBL_MAX, 0, False,
       want_fail("curve.extrapolation_not_allowed")),
       ("v @ x = DBL_MAX, AllowExtrapolation = true", DBL_MAX, 0, True,
       want_ok(DBL_MAX, "curve.extrapolation_evaluated", "fallback")),
       ("d1 @ x = DBL_MAX, AllowExtrapolation = true", DBL_MAX, 1, True,
       want_ok(F(1, 2), "curve.extrapolation_evaluated", "fallback"))],
      "the exact normalized coordinate IS representable but rnd(x - CenterX) is not: the "
      "accepted path fails, the opt-in fallback forms it without materializing the "
      "difference, and nothing is clamped")

model("NORM-EXTRAP-OVF", [F(1), F(1)], -(F(2) ** 1023), F(2) ** 1022,
      (-(F(3) * F(2) ** 1022), -(F(2) ** 1022)),
      [("v @ x = 2^1023, AllowExtrapolation = false", F(2) ** 1023, 0, False,
       want_fail("curve.extrapolation_not_allowed")),
       ("v @ x = 2^1023, AllowExtrapolation = true", F(2) ** 1023, 0, True,
       want_ok(F(5), "curve.extrapolation_evaluated", "fallback")),
       ("d1 @ x = 2^1023, AllowExtrapolation = true", F(2) ** 1023, 1, True,
       want_ok(F(1) / F(2) ** 1022, "curve.extrapolation_evaluated", "fallback")),
       ("v @ x = TrainingXMax (in domain, accepted path)", -(F(2) ** 1022), 0, False,
       want_ok(F(2), None, "accepted"))],
      "F151 mandatory witness: CenterX = -2^1023, ScaleX = 2^1022, training interval "
      "[-3 * 2^1022, -2^1022], coordinate 2^1023.  The direct subtraction is 2^1024 and "
      "overflows; the exact normalized coordinate is 4 and the expected value is 5")

model("NORM-IN-DOMAIN-OVF", [F(1), F(1)], -DBL_MAX, F(2), (-DBL_MAX, DBL_MAX),
      [("v @ x = DBL_MAX, AllowExtrapolation = false", DBL_MAX, 0, False,
       want_fail("curve.numerical_failure", "normalization not representable", None, "accepted")),
       ("v @ x = DBL_MAX, AllowExtrapolation = true", DBL_MAX, 0, True,
       want_fail("curve.numerical_failure", "normalization not representable", None, "accepted")),
       ("d1 @ x = DBL_MAX, AllowExtrapolation = false", DBL_MAX, 1, False,
       want_fail("curve.numerical_failure", "normalization not representable", None, "accepted")),
       ("d1 @ x = DBL_MAX, AllowExtrapolation = true", DBL_MAX, 1, True,
       want_fail("curve.numerical_failure", "normalization not representable", None, "accepted")),
       ("d2 @ x = DBL_MAX, AllowExtrapolation = true", DBL_MAX, 2, True,
       want_fail("curve.numerical_failure", "normalization not representable", None, "accepted"))],
      "F157 regression: CenterX = -DBL_MAX, ScaleX = 2, training interval [-DBL_MAX, DBL_MAX] and "
      "the coordinate DBL_MAX is INSIDE the inclusive interval, so the fallback is not eligible "
      "under either policy; rnd(x - CenterX) = 2 * DBL_MAX is nonfinite and the accepted curve.numerical_failure "
      "publishes with no extrapolation warning on the value and derivative surfaces")

model("CANCEL-POW10", [F(math.comb(10, j)) * (F(-1) if (10 - j) % 2 else F(1)) for j in range(11)],
      F(0), F(1), (F(0), d64("1.000000001")),
      [("v @ z = 1 + 2^-30", badd(F(1), F(2) ** -30), 0, False, want_ok()),
       ("d1 @ z = 1 + 2^-30", badd(F(1), F(2) ** -30), 1, False, want_ok()),
       ("d2 @ z = 1 + 2^-30", badd(F(1), F(2) ** -30), 2, False, want_ok())],
             "the expanded binomial (z-1)^10 evaluated just right of z = 1: the exact value is "
             "2^-300 while the term magnitudes reach 1024, so only an absolute band is defensible")

# --------------------------------------------------------------------------- #
# targeted F154 witnesses: unrecovered intermediate underflow and actual recovery
# --------------------------------------------------------------------------- #

model("DER-INTERMEDIATE-UNDERFLOW-UNRECOVERED", [F(0), F(2) ** 1023, EPS], F(0), F(1),
      (F(0), F(1)),
      [("d1 @ x = 1/8", F(1, 8), 1, False,
       want_fail("curve.numerical_failure", "derivative intermediate underflow",
                 "curve.nonzero_underflow"))],
      "targeted witness: the derivative sequence is [2^1023, 2^-1073] and z = 1/8.  The bounded "
      "window of N-6a finds no safe prescale (shift_min 2 exceeds shift_max -1), so the applied "
      "shift is zero and the recurrence runs unscaled.  Its second product 2^-1076 rounds to zero "
      "at the multiply, which is a detected nonzero-to-zero event, and the recurrence value is "
      "exactly zero.  The event is NOT silently accepted: the request is classified curve.numerical_failure "
      "carrying curve.nonzero_underflow, no misleading exact zero is published, and because "
      "the applied shift is already zero no identical unscaled retry is repeated")

model("DER-RETRY-UNSCALED-RECOVERY", [F(0), EPS, F(0), F(2) ** 1019], F(0), F(1),
      (F(-1), F(1)),
      [("d1 @ x = 7/4, AllowExtrapolation = true", F(7, 4), 1, True,
       want_ok(F(147) * F(2) ** 1015, "curve.extrapolation_evaluated"))],
      "targeted witness: the derivative sequence is [epsilon, 0, 3 * 2^1019] and z = 7/4.  The "
      "bounded window allows shift 2 and the prescaled sequence is exact, but the prescaled "
      "recurrence overflows, so the bounded unscaled retry of N-6r runs exactly once and is finite "
      "and free of a nonzero-to-zero product.  The published derivative is exactly 147 * 2^1015 in "
      "original coordinate units, with curve.extrapolation_evaluated because 7/4 lies outside [-1, 1]")

# --------------------------------------------------------------------------- #
# batch semantics: value batches only (there is no batch derivative surface)
# --------------------------------------------------------------------------- #

def batch(name, coef, center, scale, bounds, coords, allow, want_count, want_failure, note=""):
    print()
    print("=== BATCH %s  N=%d ===" % (name, len(coords)))
    print("  MODEL     CenterX = %s ; ScaleX = %s ; coefficients = [%s]"
          % (fmt(mp(center), 22), fmt(mp(scale), 22),
             ", ".join(fmt(mp(v), 22) for v in coef)))
    print("  MODEL     training interval = [%s, %s]"
          % (fmt(mp(bounds[0]), 22), fmt(mp(bounds[1]), 22)))
    print("  INPUT     coordinates (order and duplicates preserved exactly) = [%s]"
          % ", ".join(fmt(mp(v), 22) for v in coords))
    codes, extrapolated, any_failure = [], 0, False
    for x in coords:
        r = evaluate_core(coef, center, scale, bounds, x, 0, allow)
        codes.append(r["code"])
        if r["code"] == "success" and r["extrapolated"]:
            extrapolated += 1
        if r["code"] != "success":
            any_failure = True
    for index, (x, code) in enumerate(zip(coords, codes)):
        inside = bounds[0] <= x <= bounds[1] if x not in NONFINITE else False
        print("  COORD     [%d] x = %s -> %s%s"
              % (index, fmt(mp(x), 22) if x not in NONFINITE else x, code,
                 "" if inside else "  (out of domain)"))
    print("  COUNT     ExtrapolatedCoordinateCount = %d (successful evaluations outside the "
          "inclusive interval only)" % extrapolated)
    expect("%s ExtrapolatedCoordinateCount" % name, extrapolated == want_count,
           "expected %d, got %d" % (want_count, extrapolated))
    expect("%s count bounds" % name, 0 <= extrapolated <= len(coords),
           "N = %d, count = %d" % (len(coords), extrapolated))
    expect("%s all-or-nothing" % name, any_failure == want_failure,
           "expected failure = %s" % str(want_failure))
    print("  PUBLISH   %s" % ("complete Values[] of length %d with the count" % len(coords)
                              if not any_failure else
                              "no Values[] and no partial result: the batch fails at the first "
                              "failing coordinate in input order"))
    if note:
        print("  NOTE      %s" % note)


batch("MIXED-DOMAIN-REJECT", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [F(0), F(2), F(4), F(10), F(2), F(-1)], False, 0, True,
      "the default policy: one out-of-domain coordinate rejects the whole batch")

batch("MIXED-DOMAIN-ALLOW", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [F(0), F(2), F(4), F(10), F(2), F(-1)], True, 2, False,
      "AllowExtrapolation = true: two coordinates are evaluated outside the interval, so the "
      "count is 2 and the warning curve.extrapolation_evaluated is attached once")

batch("DUPLICATES-BOUNDARY", [F(1), F(-4), F(-4)], F(2), F(2), (F(0), F(4)),
      [F(0), F(0), F(4), F(4), F(2), F(2)], True, 0, False,
      "duplicated boundary coordinates are in domain (the interval is inclusive) and are "
      "never counted as extrapolated")

batch("EMPTY-BATCH", [F(7), F(4)], F(2), F(2), (F(0), F(4)), [], True, 0, False,
      "an empty batch publishes an empty successful result with count 0 and no warning")

batch("BATCH-NONFINITE-COORDINATE", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [F(2), "nan", F(10)], True, 1, True,
      "a nonfinite coordinate is curve.invalid_coordinate in every mode, never "
      "curve.extrapolation_not_allowed")

batch("BATCH-VALUE-NUMERICAL-FAILURE", [F(1), F(1)], -DBL_MAX, F(2), (-DBL_MAX, DBL_MAX),
      [DBL_MAX, F(0)], False, 0, True,
      "an in-domain coordinate whose accepted normalization overflows fails the whole value "
      "batch: the overflow-aware fallback is NOT used inside the training interval")

batch("BATCH-VALUE-NUMERICAL-FAILURE-EXPLICIT", [F(1), F(1)], -DBL_MAX, F(2), (-DBL_MAX, DBL_MAX),
      [DBL_MAX, F(0)], True, 0, True,
      "F157: the same in-domain batch with AllowExtrapolation = true still fails atomically with "
      "curve.numerical_failure, publishes no Values[] and no partial result, counts nothing as "
      "extrapolated and carries no extrapolation warning")

# --------------------------------------------------------------------------- #
# scaling sweeps: what the submitted composition actually loses
# --------------------------------------------------------------------------- #

print()
print("=== scaling sweeps: representable finals, exponent-aware vs the submitted k-fold ===")

mantissas = [F(1), F(3, 2), F(5, 4), F(1023, 1024), F(19, 16), F(7, 4), F(15, 8)]
checked = 0
lost_power = 0
lost_power_near = 0
lost_fold_far = 0
lost_fold_near = 0
doubly_rounded = 0
for nf in mantissas + [-m for m in mantissas]:
    for ef in (-1074, -1073, -1072, -1024, -1023, -600, -53, -1, 0, 1, 2, 300, 1022, 1023):
        num = nf * F(2) ** ef
        if rnd(num) != num:
            continue
        for sf in mantissas:
            for es in (-1074, -1073, -1024, -600, -53, -1, 0, 1, 2, 300, 1022, 1023):
                scale = sf * F(2) ** es
                if rnd(scale) != scale or scale <= 0:
                    continue
                for order in (1, 2):
                    exact = num / scale ** order
                    final_ok = rnd(exact) is not None and rnd(exact) != 0
                    ok_power, value_power, _ = scale_power(num, scale, order)
                    ok_fold, value_fold, _ = derivative_scaled_kfold(num, scale, order)
                    checked += 1
                    if not final_ok:
                        continue
                    ratio = abs(exact) / MIN_SUBNORMAL
                    near = F(1, 2) * (1 - 4 * MACHINE_EPSILON) <= ratio <= F(1, 2) * (1 + 4 * MACHINE_EPSILON)
                    if not ok_power:
                        if near:
                            lost_power_near += 1
                        else:
                            lost_power += 1
                    if not ok_fold:
                        if near:
                            lost_fold_near += 1
                        else:
                            lost_fold_far += 1
                    if ok_power and rnd(exact) != value_power:
                        doubly_rounded += 1
print("  combinations checked = %d" % checked)
print("  exponent-aware scaling: representable finals lost away from the rejection boundary = %d ; "
      "within the mantissa-composition band at the half-epsilon boundary = %d" % (lost_power, lost_power_near))
print("  submitted k-fold quotient: representable finals lost away from the rejection boundary = %d ; "
      "within that band = %d" % (lost_fold_far, lost_fold_near))
print("  accepted results differing from the correctly rounded exact quotient (expected mantissa "
      "double rounding, never a rejection) = %d" % doubly_rounded)
expect("exponent-aware scaling loses no representable final away from the boundary", lost_power == 0,
       "lost = %d" % lost_power)
expect("the submitted k-fold quotient loses representable finals away from the boundary (N-14 withdrawn)",
       lost_fold_far > 0, "lost = %d" % lost_fold_far)

print()
print("=== DER-SUBNORMAL-ROUNDING: the half-epsilon rounding boundary of the scaling step ===")
half = MIN_SUBNORMAL / 2
step = MIN_SUBNORMAL / F(2) ** 52
expect("epsilon / 1.5 rounds to epsilon although the exact quotient is below epsilon",
       bdiv(EPS, F(3, 2)) == EPS, "rnd(2/3 * 2^-1074) = %s" % fmt(bdiv(EPS, F(3, 2)), 25))
expect("an exact quotient just below half-epsilon rounds to zero", rnd(half - step) == F(0), "")
expect("an exact quotient at exactly half-epsilon rounds to zero (ties to even)", rnd(half) == F(0), "")
expect("an exact quotient just above half-epsilon rounds to epsilon", rnd(half + step) == EPS, "")
expect("epsilon / 4 rounds to zero", bdiv(EPS, F(4)) == F(0), "")
print("  nonzero-underflow is therefore defined against the correctly rounded result, not against "
      "the interval below epsilon: a nonzero exact quotient is rejected exactly when it rounds to "
      "zero, and the boundary is half the smallest subnormal unit with ties to even")

print()
print("=== where a binary64 zero can and cannot come from (F154) ===")
found = 0
for a_exp in range(-1074, -1000):
    for b_exp in range(-1074, -1000):
        a = F(2) ** a_exp
        b = -F(2) ** b_exp
        s = badd(a, b)
        if s == 0 and a + b != 0:
            found += 1
expect("no nonzero binary64 SUM rounds to zero", found == 0, "counterexamples = %d" % found)
product_zero = bmul(F(2) ** -1073, F(2) ** -300)
expect("a nonzero binary64 PRODUCT does round to zero, so intermediate underflow is a "
       "product event and is not confined to the final scaling composition",
       product_zero == F(0), "rnd(2^-1073 * 2^-300) = %s" % fmt(product_zero, 25))
expect("the same operands are nonzero exactly and their exact product is nonzero",
       F(2) ** -1073 * F(2) ** -300 != F(0), "")
print("  the derivative surface therefore detects a product of two nonzero operands that rounds "
      "to zero at the multiply itself (two comparisons) and classifies it; a cancellation to zero, "
      "which needs the operands to cancel exactly, remains an exact published zero with no "
      "underflow classification, and the accepted value-evaluation recurrence is unchanged")

print()
print("=== closed-form sums at the degree ceiling ===")
sum_j = sum(j for j in range(1, 63))
sum_jj = sum(j * (j - 1) for j in range(2, 63))
expect("sum j for j = 1..62 equals 1953", sum_j == 1953, "computed = %d" % sum_j)
expect("sum j(j-1) for j = 2..62 equals 79422", sum_jj == 79422, "computed = %d" % sum_jj)
print("  the submitted figure 38844 is the double of 19422, not the sum of j(j-1); the ceiling "
      "second derivative of the all-ones degree-62 model at z = 1 is %d" % sum_jj)

# --------------------------------------------------------------------------- #
# resource estimates: the R1 inventory reconciled with its closed form (F152)
# --------------------------------------------------------------------------- #

LONG_MAX = 2 ** 63 - 1
MIN_VALID_MEMORY_MEGABYTES = 1
DERIVATIVE_ESTIMATE_VERSION = 4
EXTRAPOLATION_EXTRA_WORK_PER_COORDINATE = 4
WARNING_INVENTORY_BYTES = 64
DERIVATIVE_SEQUENCE_ALLOCATIONS = 2
BYTES_PER_DOUBLE = 8


def scalar_evaluation_work(degree):
    return 2 * (degree + 1) + 5


def scalar_evaluation_memory_bytes():
    return 480


def batch_evaluation_work(degree, count):
    return scalar_evaluation_work(degree) * count + 32


def batch_evaluation_memory_bytes(count):
    return 32 * count + 304


def derivative_inventory(degree, order):
    """The itemized derivative inventory: (item, work, memory)."""
    p = degree + 1
    return [
        ("derivative order validation and capability probe", 3, 0),
        ("structural-zero scan over j >= k", max(0, p - order), 0),
        ("derivative coefficient sequence, unscaled (factor and one product per coefficient)",
         2 * max(0, p - order), BYTES_PER_DOUBLE * max(0, p - order)),
        ("prescaled attempt sequence (a second retained array of the same length)",
         0, BYTES_PER_DOUBLE * max(0, p - order)),
        ("prescale exponent scan and exact power-of-two rescale", max(0, p - order), 0),
        ("exponent-aware scaling: k mantissa divisions, exponent bookkeeping, one ScaleB",
         4 * order + 3, 0),
        ("intermediate-underflow detection at each recurrence multiply", max(0, p - order), 0),
        ("bounded unscaled retry (one extra recurrence pass, no new allocation)",
         2 * max(0, p - order) + 1, 0),
        ("warning object and warning collection (bounded)", 4, WARNING_INVENTORY_BYTES),
    ]


def derivative_delta_closed_form(p, order):
    """Closed form of the itemized derivative delta inventory."""
    return 7 * max(0, p - order) + 4 * order + 11


def derivative_delta_work(degree, order):
    return sum(item[1] for item in derivative_inventory(degree, order))


def derivative_delta_memory(degree, order):
    return sum(item[2] for item in derivative_inventory(degree, order))


def scalar_derivative_work(degree, order):
    return scalar_evaluation_work(degree) + derivative_delta_work(degree, order)


def scalar_derivative_memory_bytes(degree, order):
    return scalar_evaluation_memory_bytes() + derivative_delta_memory(degree, order)


def closed_form_derivative_work(degree, order):
    p = degree + 1
    return (2 * p + 5) + derivative_delta_closed_form(p, order)


def closed_form_derivative_memory(degree, order):
    p = degree + 1
    return 480 + BYTES_PER_DOUBLE * DERIVATIVE_SEQUENCE_ALLOCATIONS * max(0, p - order) + WARNING_INVENTORY_BYTES


def selected_estimate_version(degree, order, allow):
    if order > 0 or allow:
        return DERIVATIVE_ESTIMATE_VERSION
    return 2 if degree == 1 else 3


def batch_extrapolation_work(degree, count):
    return (scalar_evaluation_work(degree) + EXTRAPOLATION_EXTRA_WORK_PER_COORDINATE) * count + 32


def batch_extrapolation_memory_bytes(count):
    return batch_evaluation_memory_bytes(count) + WARNING_INVENTORY_BYTES


def scalar_extrapolation_work(degree):
    """Scalar value evaluation with AllowExtrapolation = true: the accepted scalar
    charge plus the overflow-aware normalization fallback and the extrapolation
    warning charge, stated per coordinate (F155)."""
    return scalar_evaluation_work(degree) + EXTRAPOLATION_EXTRA_WORK_PER_COORDINATE


def scalar_extrapolation_memory_bytes():
    return scalar_evaluation_memory_bytes() + WARNING_INVENTORY_BYTES


def saturating_multiply(left, right):
    if left == 0 or right == 0:
        return 0
    return LONG_MAX if left > LONG_MAX // right else left * right


def memory_budget_bytes(max_megabytes):
    return saturating_multiply(max_megabytes, 1024 * 1024)


def admitted(work, memory_bytes, max_iterations, max_megabytes):
    """Public admission: work in MaxIterations units, memory in whole megabytes."""
    return work <= max_iterations and memory_bytes <= memory_budget_bytes(max_megabytes)


print()
print("=== derivative estimates: itemized inventory and the closed forms")
print("  W(d, k) = (2p + 5) + 7 max(0, p - k) + 4k + 11 ; M(d, k) = 480 + 16 max(0, p - k) + 64 ; p = d + 1"
      "  (F158: two retained coefficient sequences of max(0, p - k) doubles)")
for degree in (0, 1, 2, 3, 6, 10, 62):
    for order in (1, 2):
        p = degree + 1
        items = derivative_inventory(degree, order)
        work = derivative_delta_work(degree, order)
        memory = derivative_delta_memory(degree, order)
        print("  d=%2d k=%d p=%2d  inventory work = %d ; closed-form delta = %d"
              % (degree, order, p, work, derivative_delta_closed_form(p, order)))
        expect("inventory work equals the closed-form delta (d=%d,k=%d)" % (degree, order),
               work == derivative_delta_closed_form(p, order),
               "inventory = %d, closed form = %d" % (work, derivative_delta_closed_form(p, order)))
        w = scalar_derivative_work(degree, order)
        m = scalar_derivative_memory_bytes(degree, order)
        expect("scalar derivative work closed form (d=%d,k=%d)" % (degree, order),
               w == closed_form_derivative_work(degree, order),
               "inventory = %d, closed form = %d" % (w, closed_form_derivative_work(degree, order)))
        expect("scalar derivative memory closed form (d=%d,k=%d)" % (degree, order),
               m == closed_form_derivative_memory(degree, order),
               "inventory = %d, closed form = %d" % (m, closed_form_derivative_memory(degree, order)))
        print("    W = %d ; M = %d ; accepted scalar evaluation W = %d ; M = 480 ; "
              "the derivative adds %d work and %d bytes"
              % (w, m, scalar_evaluation_work(degree), derivative_delta_closed_form(p, order), memory))
        expect("the derivative delta memory covers both retained sequences (d=%d,k=%d)" % (degree, order),
               derivative_delta_memory(degree, order)
               == BYTES_PER_DOUBLE * DERIVATIVE_SEQUENCE_ALLOCATIONS * max(0, p - order) + WARNING_INVENTORY_BYTES,
               "delta = %d bytes" % derivative_delta_memory(degree, order))
        for item in items:
            print("      %-72s work %d  memory %d" % item)
print("  ceiling degree 62, order 2: W = %d ; M = %d"
      % (scalar_derivative_work(62, 2), scalar_derivative_memory_bytes(62, 2)))

print()
print("=== scalar extrapolation estimates stated explicitly (F155)")
for degree in (1, 2, 62):
    w = scalar_extrapolation_work(degree)
    m = scalar_extrapolation_memory_bytes()
    print("  d=%2d value path, AllowExtrapolation = true : W = %d ; M = %d bytes "
          "(accepted default W = %d ; M = %d bytes)"
          % (degree, w, m, scalar_evaluation_work(degree), scalar_evaluation_memory_bytes()))
    expect("scalar extrapolation differs from the accepted scalar estimate by exactly the stated charge (d=%d)" % degree,
           w - scalar_evaluation_work(degree) == EXTRAPOLATION_EXTRA_WORK_PER_COORDINATE
           and m - scalar_evaluation_memory_bytes() == WARNING_INVENTORY_BYTES,
           "dW = %d, dM = %d" % (w - scalar_evaluation_work(degree), m - scalar_evaluation_memory_bytes()))
    expect("the batch extrapolation estimate is the scalar extrapolation charge times N plus the batch constant (d=%d)" % degree,
           batch_extrapolation_work(degree, 4) == scalar_extrapolation_work(degree) * 4 + 32,
           "batch W = %d, scalar*4+32 = %d" % (batch_extrapolation_work(degree, 4), scalar_extrapolation_work(degree) * 4 + 32))
    print("  d=%2d N=4 batch extrapolation W = %d ; M = %d bytes (batch constants, not the scalar ones)"
          % (degree, batch_extrapolation_work(degree, 4), batch_extrapolation_memory_bytes(4)))

print()
print("=== estimate version selection and extrapolation neutrality ===")
for degree in (1, 2, 62):
    for allow in (False, True):
        print("  d=%2d value path, AllowExtrapolation = %-5s -> estimate version %d"
              % (degree, str(allow).lower(), selected_estimate_version(degree, 0, allow)))
    for order in (1, 2):
        print("  d=%2d derivative order %d -> estimate version %d"
              % (degree, order, selected_estimate_version(degree, order, False)))
for degree in (1, 2, 62):
    n = 4
    default_w = batch_evaluation_work(degree, n)
    default_m = batch_evaluation_memory_bytes(n)
    optin_w = batch_extrapolation_work(degree, n)
    optin_m = batch_extrapolation_memory_bytes(n)
    print("  d=%2d N=%d  default W = %d, M = %d ; opt-in extrapolation W = %d, M = %d"
          % (degree, n, default_w, default_m, optin_w, optin_m))
    expect("default-policy batch estimates are the accepted figures (d=%d)" % degree,
           default_w == (2 * (degree + 1) + 5) * n + 32 and default_m == 32 * n + 304,
           "W = %d, M = %d" % (default_w, default_m))
    expect("opt-in extrapolation differs by exactly the stated charge (d=%d)" % degree,
           optin_w - default_w == EXTRAPOLATION_EXTRA_WORK_PER_COORDINATE * n
           and optin_m - default_m == WARNING_INVENTORY_BYTES,
           "dW = %d, dM = %d" % (optin_w - default_w, optin_m - default_m))

print()
print("=== saturating estimate arithmetic ===")
expect("8 * (Long.MaxValue/4 + 1) saturates", saturating_multiply(8, LONG_MAX // 4 + 1) == LONG_MAX, "")
expect("32 * Long.MaxValue saturates", saturating_multiply(32, LONG_MAX) == LONG_MAX, "")

print()
print("=== public NumericBudget admission boundaries (executable, not estimator arithmetic) ===")
for degree in (0, 1, 2, 3, 6, 10, 62):
    for order in (1, 2):
        w = scalar_derivative_work(degree, order)
        m = scalar_derivative_memory_bytes(degree, order)
        expect("a fixed-work operation is admitted at budget W and rejected at budget W-1 (d=%d,k=%d)" % (degree, order),
               admitted(w, m, w, MIN_VALID_MEMORY_MEGABYTES)
               and not admitted(w, m, w - 1, MIN_VALID_MEMORY_MEGABYTES),
               "W = %d" % w)
        expect("the scalar derivative memory estimate is below one megabyte and is admitted at the "
               "minimum valid budget (d=%d,k=%d)" % (degree, order),
               m < 1024 * 1024 and admitted(w, m, LONG_MAX, MIN_VALID_MEMORY_MEGABYTES),
               "M = %d bytes" % m)
print("  work is admitted at the exact estimate and rejected one unit below it, which is the executable "
      "public admission boundary; memory is compared in whole megabytes against MaxMemoryMegabytes, so "
      "every scalar derivative estimate below one megabyte is admitted at the minimum valid budget of "
      "1 MiB and no executable rejection test at a zero-megabyte budget is claimed")

print()
print("=== batch extrapolation memory-admission boundary at the whole-megabyte budget (F158)")
limit = memory_budget_bytes(MIN_VALID_MEMORY_MEGABYTES)
count = 1
while batch_extrapolation_memory_bytes(count + 1) <= limit:
    count += 1
last_admitted = count
first_rejected = count + 1
print("  N = %d -> %d bytes admitted ; N = %d -> %d bytes rejected at MaxMemoryMegabytes = %d"
      % (last_admitted, batch_extrapolation_memory_bytes(last_admitted),
         first_rejected, batch_extrapolation_memory_bytes(first_rejected), MIN_VALID_MEMORY_MEGABYTES))
expect("the last batch extrapolation coordinate count admitted at one megabyte",
       batch_extrapolation_memory_bytes(last_admitted) <= limit
       and batch_extrapolation_memory_bytes(first_rejected) > limit,
       "N = %d / %d bytes, N+1 = %d / %d bytes"
       % (last_admitted, batch_extrapolation_memory_bytes(last_admitted),
          first_rejected, batch_extrapolation_memory_bytes(first_rejected)))
for degree in (1, 2):
    expect("the batch extrapolation work boundary stays executable at that count (d=%d)" % degree,
           batch_extrapolation_work(degree, first_rejected) <= 1_000_000,
           "W = %d" % batch_extrapolation_work(degree, first_rejected))
print("  NOTE      the batch memory figure is degree-independent, so the count boundary is the same for "
      "every degree; both boundaries are exercised through the public NumericBudget admission path")


print()
print("=== summary ===")
print("mandatory checks executed = %d" % CHECKS)
if FAILURES:
    print("FAILED MANDATORY CHECKS:")
    for line in FAILURES:
        print("  %s" % line)
    raise SystemExit(1)
print("all mandatory expectations, classifications, warnings, counts and tolerance bands hold")
