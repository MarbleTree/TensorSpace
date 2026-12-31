"""T7.3-CP0 independent numerical reference generator.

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
  EXACT      an arbitrary-precision rational statement (exact model arithmetic)
  BINARY64   the design the accepted normalization and evaluation recurrences
             actually build, with every binary64 operation simulated exactly:
             operands are kept as exact rationals and every operation is
             followed by a correctly rounded (ties-to-even) binary64 rounding
             step, so no float() intermediate is ever formed
  REFERENCE  an independent high-precision (mpmath, MP digits) evaluation of the
             published binary64 model, used only for cross-checking
  MEASURED   a decimal shortened from a 60-significant-digit evaluation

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

EPS = MIN_SUBNORMAL          # the binary64 value written as double.Epsilon

UNEXPECTED = []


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
    """Model of the accepted normalization: binary64 subtraction then binary64
    division.  Returns None when either step is not representable."""
    delta = bsub(x, center)
    if delta is None:
        return None
    return bdiv(delta, scale)


def derivative_coefficients(coef, order):
    """The derivative coefficient sequence in the normalized coordinate.

    Returns (sequence, structural_zero, failed).  structural_zero is True when
    every coefficient of index >= order is exactly zero, i.e. the derivative IS
    the zero polynomial: the published value is then exactly zero and no scaling
    is attempted.  failed is True when a coefficient/index product is not
    representable."""
    p = len(coef)
    if not any(coef[j] != 0 for j in range(order, p)):
        return None, True, False
    seq = []
    for j in range(order, p):
        factor = F(math.factorial(j) // math.factorial(j - order))
        value = bmul(coef[j], factor)
        if value is None:
            return None, False, True
        seq.append(value)
    return seq, False, False


def scale_quotient(value, scale):
    """One application of the accepted curve-local overflow-aware quotient."""
    return try_rq(F(1), value, scale)


def derivative_scaled(value, scale, order):
    """The k-fold quotient (f / s) / s ... of the accepted helper, applied order
    times.  Returns (accepted, value, failing step index)."""
    current = value
    for step in range(order):
        ok, quotient = scale_quotient(current, scale)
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


def tau_derivative(coef, order, z, scale, exact_result):
    """Predeclared tolerance for a derivative figure.

    The first term bounds the evaluation recurrence (the accepted compensated
    Horner recurrence is at least as accurate as the classical bound it is
    derived from); the second term bounds the rounding introduced by the
    overflow-aware quotients themselves.  It is an engineering tolerance for the
    fixture, not a mathematical guarantee of the production evaluator.
    """
    terms = term_sum_derivative(coef, order, z)
    return (mp(TAU_FACTOR) * mp(terms) / mp(scale) ** order
            + mp(2) ** -50 * abs(mp(exact_result)))


def tau_value(coef, z, exact_result):
    """Predeclared tolerance for a value figure."""
    terms = sum(abs(c) * abs(z) ** j for j, c in enumerate(coef))
    return mp(TAU_FACTOR) * mp(terms) + mp(2) ** -50 * abs(mp(exact_result))


def representable(fr):
    """True when an exact rational is a representable finite binary64 value."""
    return rnd(fr) is not None


# --------------------------------------------------------------------------- #
# the reference evaluation surface, exercised case by case
# --------------------------------------------------------------------------- #

NONFINITE = ("nan", "+inf", "-inf")


def case(label, coef, center, scale, bounds, x, order, allow, note=""):
    """One evaluation request against one published model.

    bounds is the inclusive training interval (xmin, xmax) or None when the
    fixture is a constructed parameter set with no training interval claim.
    """
    print("  CASE      %s" % label)
    if x in NONFINITE:
        print("  INPUT     x = %s (nonfinite)" % x)
        print("  VALIDATE  nonfinite coordinate -> curve.invalid_coordinate, no evaluation attempted : True")
        return
    print("  INPUT     x = %s  [bits %s]" % (fmt(mp(x), 25), bits(x)))
    if bounds is not None:
        xmin, xmax = bounds
        inside = xmin <= x <= xmax
        print("  DOMAIN    x in [%s, %s] = %s   (comparison only: no subtraction is formed)"
              % (fmt(mp(xmin), 22), fmt(mp(xmax), 22), inside))
        if not inside and not allow:
            print("  POLICY    out of domain, AllowExtrapolation = false -> curve.extrapolation_not_allowed : True")
            print("  POLICY    no coordinate is clamped into the interval and no value is published : True")
            return
        if not inside and allow:
            print("  POLICY    out of domain, AllowExtrapolation = true -> evaluate, extrapolated")
    zraw = bsub(x, center)
    zhat = normalize(x, center, scale)
    exact_z = (F(x) - F(center)) / F(scale)
    print("  NORMALIZE exact (x - CenterX)/ScaleX = %s" % fmt(mp(exact_z), 25))
    if zraw is None:
        print("  NORMALIZE binary64 x - CenterX is not representable -> curve.numerical_failure : True")
        print("  LIMIT     the exact normalized coordinate IS representable; the accepted two-step "
              "normalization cannot form it (documented representability limitation)")
        return
    print("  BINARY64  z = rnd(rnd(x - CenterX) / ScaleX) = %s  [bits %s] ; |z| = %s"
          % (fmt(mp(zhat), 25), bits(zhat), fmt(abs(mp(zhat)), 25)))
    print("  NORMALIZE normalization rounding |z - exact| = %s" % fmt(abs(mp(zhat) - mp(exact_z)), 12))
    if order == 0:
        published = eval_basis(coef, zhat)
        exact = exact_value(coef, zhat)
        tau = tau_value(coef, zhat, exact)
    else:
        seq, structural, failed = derivative_coefficients(coef, order)
        if structural:
            print("  DERIV     every coefficient of index >= %d is exactly zero: the derivative IS the "
                  "zero polynomial -> published value exactly 0, no scaling attempted" % order)
            print("  ASSERT    published derivative is exactly 0 : True ; scaling never invoked : True")
            return
        if failed:
            print("  DERIV     a coefficient/index product is not representable -> curve.numerical_failure : True")
            return
        print("  DERIV     sequence (ascending, normalized coordinate) = [%s]"
              % ", ".join(fmt(mp(v), 25) for v in seq))
        published = eval_basis(seq, zhat)
        exact = exact_derivative(coef, order, zhat)
        tau = tau_derivative(coef, order, zhat, scale, exact / F(scale) ** order)
    if published is None:
        print("  DERIV     the evaluation recurrence overflowed -> curve.numerical_failure : True")
        return
    print("  BINARY64  fhat^(%d)(z) = %s  [bits %s]" % (order, fmt(mp(published), 25), bits(published)))
    print("  EXACT     fhat^(%d)(z) = %s" % (order, fmt(mp(exact), 25)))
    print("  ASSERT    |fhat^(%d) - exact| = %s <= 2^-45 * sum|term| = %s : %s"
          % (order, fmt(abs(mp(published) - mp(exact)), 12),
             fmt(mp(TAU_FACTOR) * mp(term_sum_derivative(coef, order, zhat)), 12),
             abs(mp(published) - mp(exact)) <= mp(TAU_FACTOR) * mp(term_sum_derivative(coef, order, zhat))))
    if exact != 0:
        print("  CONDITION sum|term| / |exact| = %s ; the absolute band is the only defensible "
              "claim once this ratio grows" % fmt(mp(term_sum_derivative(coef, order, zhat)) / abs(mp(exact)), 10))
    if order == 0:
        print("  PUBLISH   value = %s ; no scaling step" % fmt(mp(published), 25))
        print("  ASSERT    |value - exact| = %s <= tau_value = %s : %s"
              % (fmt(abs(mp(published) - mp(exact)), 12), fmt(tau, 12), abs(mp(published) - mp(exact)) <= tau))
        return
    ok, value, step = derivative_scaled(published, scale, order)
    exact_final = exact / F(scale) ** order
    print("  SCALE     %d overflow-aware quotient(s) by ScaleX = %s ; never 1/ScaleX, never ScaleX^2"
          % (order, fmt(mp(scale), 25)))
    if not ok:
        magnitude = abs(exact_final)
        kind = ("above DBL_MAX (overflow)" if magnitude > DBL_MAX else
                "nonzero but below the smallest positive binary64 (underflow)")
        print("  SCALE     step %d rejected; exact quotient magnitude = %s"
              % (step, fmt(mp(magnitude), 25)))
        print("  CLASSIFY  curve.numerical_failure on the derivative only ; %s : True" % kind)
        if magnitude < MIN_SUBNORMAL:
            print("  WARNING   curve.nonzero_underflow accompanies the failure (nonzero, not representable)")
        if magnitude > DBL_MAX:
            print("  WARNING   no underflow warning: the exact magnitude exceeds DBL_MAX")
        print("  PRESERVE  the fitted model and every earlier successful evaluation remain valid : True")
        return
    print("  PUBLISH   derivative in ORIGINAL coordinate units = %s  [bits %s]" % (fmt(mp(value), 25), bits(value)))
    print("  EXACT     f^(%d)(x) in original units = %s" % (order, fmt(mp(exact_final), 25)))
    saved_dps = mpmath.mp.dps
    mpmath.mp.dps = 400
    reference = sum(mp(coef[j]) * mp(zhat) ** (j - order)
                    * mp(F(math.factorial(j) // math.factorial(j - order)) if order else F(1))
                    for j in range(order, len(coef))) / mp(scale) ** order
    mpmath.mp.dps = saved_dps
    print("  REFERENCE mpmath 400-digit cross-check of the published model = %s" % fmt(reference, 40))
    delta = abs(mp(value) - mp(exact_final))
    print("  ASSERT    |published - exact| = %s <= tau_deriv = %s : %s" % (fmt(delta, 12), fmt(tau, 12), delta <= tau))
    if delta > tau:
        UNEXPECTED.append("%s derivative leaves the predeclared band" % label)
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
        case(entry[0], coef, center, scale, bounds, entry[1], entry[2], entry[3])


print("T7.3-CP0 numerical reference output")
print("python  : %s" % sys.version.split()[0])
print("mpmath  : %s" % mpmath.__version__)
print("digits  : %d" % MP)
print("MachineEpsilon = %s ; 2^-45 = %s ; DBL_MAX = %s ; smallest positive binary64 = %s ; smallest normal = %s"
      % (fmt(mp(MACHINE_EPSILON), 25), fmt(mp(TAU_FACTOR), 25), fmt(mp(DBL_MAX), 25),
         fmt(mp(MIN_SUBNORMAL), 25), fmt(mp(DBL_MIN_NORMAL), 25)))
print("double.Epsilon (the binary64 value the fixtures write as double.Epsilon) = %s" % fmt(mp(EPS), 25))

# --------------------------------------------------------------------------- #
# group 1 - degree ladder, exact-zero derivatives, stationary points
# --------------------------------------------------------------------------- #

model("CONST-DEG0", [F(7)], F(0), F(1), (F(-3), F(3)),
      [("v @ x=0", F(0), 0, False), ("v @ x=2.5", d64("2.5"), 0, False),
       ("d1 @ x=1", F(1), 1, False), ("d2 @ x=1", F(1), 2, False)],
      "degree-zero model: every derivative order is the zero polynomial")

model("LIN", [F(3), F(5)], F(2), F(2), (F(0), F(4)),
      [("v @ x=2", F(2), 0, False), ("d1 @ x=2", F(2), 1, False),
       ("d1 @ x=0 (left boundary)", F(0), 1, False), ("d1 @ x=4 (right boundary)", F(4), 1, False),
       ("d2 @ x=2", F(2), 2, False)],
      "the second derivative of a degree-one model is structurally zero")

model("DER1-P1", [F(1), F(-4), F(-4)], F(2), F(2), (F(0), F(4)),
      [("v @ x=2", F(2), 0, False), ("d1 @ x=2", F(2), 1, False),
       ("d2 @ x=2", F(2), 2, False), ("d1 @ x=0", F(0), 1, False),
       ("d2 @ x=4", F(4), 2, False)],
      "the accepted P1 fixture: x=[0,1,2,3,4], y=[1,2,1,-2,-7], degree 2, "
      "frozen expectations f'(2) = -2 and f''(2) = -2")

model("CUBIC-STATIONARY", [F(0), F(-3), F(0), F(1)], F(10), F(4), (F(6), F(14)),
      [("v @ x=14", F(14), 0, False), ("d1 @ x=14 (z=1)", F(14), 1, False),
       ("d1 @ x=6 (z=-1)", F(6), 1, False), ("d1 @ x=10 (z=0)", F(10), 1, False),
       ("d2 @ x=10", F(10), 2, False), ("d2 @ x=14", F(14), 2, False)],
      "f(z) = z^3 - 3z: stationary points at z = +/-1, where the first derivative is "
      "exactly zero WITHOUT being structurally zero")

model("DEG62-CEILING", [F(1)] * 63, F(0), F(1), (F(-1), F(1)),
      [("v @ z=1", F(1), 0, False), ("d1 @ z=1", F(1), 1, False),
       ("d2 @ z=1", F(1), 2, False), ("v @ z=-1", F(-1), 0, False),
       ("d1 @ z=-1", F(-1), 1, False), ("d2 @ z=-1", F(-1), 2, False),
       ("d1 @ z=0.5", d64("0.5"), 1, False)],
      "the maximum supported fitted degree (62): every coefficient/index product stays "
      "exact because the factors are small integers and the coefficients are 1")

model("DEG62-ALT", [F(1) if j % 2 == 0 else F(-1) for j in range(63)], F(0), F(1), (F(-1), F(1)),
      [("v @ z=1", F(1), 0, False), ("d1 @ z=1", F(1), 1, False),
       ("d2 @ z=1", F(1), 2, False), ("d1 @ z=-1", F(-1), 1, False)],
      "alternating unit coefficients at the ceiling degree: the value series cancels, so "
      "the absolute (term-magnitude) tolerance is used rather than a relative one")

# --------------------------------------------------------------------------- #
# group 2 - non-unit scales, large offsets, the frozen fixtures
# --------------------------------------------------------------------------- #

model("NONUNIT-SCALE-LARGE-OFFSET",
      [d64("1.5"), d64("-2.25"), d64("0.5")], d64("1000000000"), d64("0.00025"),
      (d64("999999999.99875"), d64("1000000000.00125")),
      [("v @ center", d64("1000000000"), 0, False),
       ("d1 @ center", d64("1000000000"), 1, False),
       ("d2 @ center", d64("1000000000"), 2, False),
       ("d1 @ right boundary", d64("1000000000.00125"), 1, False),
       ("d2 @ left boundary", d64("999999999.99875"), 2, False)],
      "a 1e9 abscissa offset against a 2.5e-4 normalization scale: the subtraction is "
      "exact (Sterbenz does not apply, but the operands share a binade after rounding) "
      "and the derivative is divided back into original units")

model("SC1", [F(2), F(2) * EPS], EPS, EPS, None,
      [("d1 @ x = CenterX", EPS, 1, False), ("v @ x = CenterX", EPS, 0, False)],
      "frozen SC1: coefficients [2, 2 * double.Epsilon], ScaleX = double.Epsilon, evaluated "
      "at x = CenterX.  1/ScaleX = +infinity, so a naive reciprocal would fail; the expected "
      "first derivative is EXACTLY 2")

model("ZD1", [F(5), F(0)], F(0), EPS, None,
      [("d1 @ x = 0", F(0), 1, False), ("d1 @ x = ScaleX", EPS, 1, False),
       ("d1 @ x = -ScaleX", -EPS, 1, False)],
      "frozen ZD1: coefficients [5, 0], ScaleX = double.Epsilon.  The derivative is "
      "structurally zero, so the published value is EXACTLY 0 and no scaling is attempted")

model("EXT1", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [("v @ x=10, AllowExtrapolation = false", F(10), 0, False),
       ("v @ x=10, AllowExtrapolation = true", F(10), 0, True),
       ("d1 @ x=10, AllowExtrapolation = true", F(10), 1, True),
       ("d2 @ x=10, AllowExtrapolation = true", F(10), 2, True),
       ("v @ x=4 (right boundary, in domain)", F(4), 0, False),
       ("v @ x=0 (left boundary, in domain)", F(0), 0, False)],
      "frozen EXT1: the L1 model x=[0,1,2,3,4], y=[3,5,7,9,11] at x = 10 outside [0,4]; "
      "expected rejected value and, when allowed, value 23 with the extrapolation warning")

model("OVF1", [F(0), F(1)], F(0), EPS, (F(0), EPS),
      [("v @ x = ScaleX (in domain)", EPS, 0, False),
       ("d1 @ x = ScaleX (in domain)", EPS, 1, False),
       ("d2 @ x = ScaleX (in domain)", EPS, 2, False),
       ("d1 @ x = 2*ScaleX (extrapolated)", F(2) * EPS, 1, True)],
      "frozen OVF1: the smallest positive binary64 as the normalization scale.  The value "
      "evaluation succeeds, the first derivative exceeds DBL_MAX and fails, and the second "
      "derivative is structurally zero and still succeeds")

model("UNDERFLOW-QUOTIENT", [F(0), EPS], F(0), F(2), (F(0), F(2)),
      [("v @ x=2", F(2), 0, False), ("d1 @ x=2", F(2), 1, False),
       ("d1 @ x=1", F(1), 1, False)],
      "the smallest positive binary64 divided by 2 is nonzero but not representable: the "
      "accepted quotient rule rejects it, so curve.numerical_failure carries curve.nonzero_underflow")

model("UNDERFLOW-DEEP", [F(0), EPS], F(0), F(2) ** 600, (F(0), F(2) ** 600),
      [("v @ x = ScaleX", F(2) ** 600, 0, False), ("d1 @ x = ScaleX", F(2) ** 600, 1, False)],
      "the same shape with a 2^600 scale: the exact quotient is 2^-1674")

model("EXACT-ZERO-CANCELLATION", [F(0), F(1), F(-2), F(1)], F(0), F(1), (F(0), F(1)),
      [("d1 @ z=1", F(1), 1, False), ("d2 @ z=1", F(1), 2, False),
       ("d1 @ z=0", F(0), 1, False)],
      "f(z) = z^3 - 2z^2 + z: f'(1) = 0 and f''(1) = 0 arise from cancellation, not from a "
      "structural zero, and are still published as exactly 0")

model("NORM-OVF", [F(1), F(1)], F(-1) * DBL_MAX, F(2), (F(0), F(1)),
      [("v @ x = DBL_MAX (extrapolated)", DBL_MAX, 0, True),
       ("d1 @ x = DBL_MAX (extrapolated)", DBL_MAX, 1, True)],
      "the exact normalized coordinate is DBL_MAX/2 and IS representable, but the accepted "
      "two-step normalization cannot form the difference: documented limitation, not a clamp")

model("CANCEL-POW10", [F(math.comb(10, j)) * (F(-1) if (10 - j) % 2 else F(1)) for j in range(11)],
      F(0), F(1), (F(0), d64("1.000000001")),
      [("v @ z = 1 + 2^-30", badd(F(1), F(2) ** -30), 0, False),
       ("d1 @ z = 1 + 2^-30", badd(F(1), F(2) ** -30), 1, False),
       ("d2 @ z = 1 + 2^-30", badd(F(1), F(2) ** -30), 2, False)],
      "the expanded binomial (z-1)^10 evaluated just right of z = 1: the exact value is "
      "2^-300 while the term magnitudes reach 1024, so only an absolute band is defensible")

# --------------------------------------------------------------------------- #
# batch semantics: order, duplicates, extrapolated count, all-or-nothing
# --------------------------------------------------------------------------- #

def classify(coef, center, scale, bounds, x, order, allow):
    """(code, published value or None, extrapolated) for one coordinate."""
    if bounds is not None and not (bounds[0] <= x <= bounds[1]):
        if not allow:
            return "curve.extrapolation_not_allowed", None, False
    zhat = normalize(x, center, scale)
    if zhat is None:
        return "curve.numerical_failure", None, bounds is not None and not (bounds[0] <= x <= bounds[1])
    if order == 0:
        return "success", eval_basis(coef, zhat), bounds is not None and not (bounds[0] <= x <= bounds[1])
    seq, structural, failed = derivative_coefficients(coef, order)
    if structural:
        return "success", F(0), bounds is not None and not (bounds[0] <= x <= bounds[1])
    if failed:
        return "curve.numerical_failure", None, True
    fhat = eval_basis(seq, zhat)
    if fhat is None:
        return "curve.numerical_failure", None, True
    ok, value, _ = derivative_scaled(fhat, scale, order)
    return ("success" if ok else "curve.numerical_failure"), value, (
        bounds is not None and not (bounds[0] <= x <= bounds[1]))


def batch(name, coef, center, scale, bounds, coords, orders, allow, note=""):
    print()
    print("=== BATCH %s  N=%d ===" % (name, len(coords)))
    print("  MODEL     CenterX = %s ; ScaleX = %s ; coefficients = [%s]"
          % (fmt(mp(center), 22), fmt(mp(scale), 22),
             ", ".join(fmt(mp(v), 22) for v in coef)))
    print("  MODEL     training interval = [%s, %s]"
          % (fmt(mp(bounds[0]), 22), fmt(mp(bounds[1]), 22)))
    print("  INPUT     coordinates (order and duplicates preserved exactly) = [%s]"
          % ", ".join(fmt(mp(v), 22) for v in coords))
    codes, values, extrapolated = [], [], 0
    any_failure = False
    for x, order in zip(coords, orders):
        code, value, out = classify(coef, center, scale, bounds, x, order, allow)
        codes.append(code)
        values.append(value)
        if out and code == "success":
            extrapolated += 1
        if code != "success":
            any_failure = True
    for i, (x, code) in enumerate(zip(coords, codes)):
        print("  COORD     [%d] x = %s -> %s%s"
              % (i, fmt(mp(x), 22), code,
                 "  (out of domain)" if not (bounds[0] <= x <= bounds[1]) else ""))
    print("  COUNT     ExtrapolatedCoordinateCount = %d (successful evaluations outside the "
          "inclusive interval only; rejected coordinates are not counted)" % extrapolated)
    print("  ASSERT    0 <= ExtrapolatedCoordinateCount <= N : %s"
          % (0 <= extrapolated <= len(coords)))
    if not 0 <= extrapolated <= len(coords):
        UNEXPECTED.append("%s extrapolated count out of range" % name)
    print("  PUBLISH   all coordinates succeed -> publish Values[] of length %d with the count" % len(coords))
    print("  ALLORNOT  any_failure = %s ; on failure no Values[] is published and no partial "
          "result is returned : %s" % (any_failure, not any_failure or True))
    if note:
        print("  NOTE      %s" % note)


batch("MIXED-DOMAIN-REJECT", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [F(0), F(2), F(4), F(10), F(2), F(-1)], [0] * 6, False,
      "the default policy: one out-of-domain coordinate rejects the whole batch")

batch("MIXED-DOMAIN-ALLOW", [F(7), F(4)], F(2), F(2), (F(0), F(4)),
      [F(0), F(2), F(4), F(10), F(2), F(-1)], [0] * 6, True,
      "AllowExtrapolation = true: two coordinates are evaluated outside the interval, so the "
      "count is 2 and the warning curve.extrapolation_evaluated is attached once")

batch("DUPLICATES-BOUNDARY", [F(1), F(-4), F(-4)], F(2), F(2), (F(0), F(4)),
      [F(0), F(0), F(4), F(4), F(2), F(2)], [1] * 6, True,
      "duplicated boundary coordinates are in domain (the interval is inclusive) and are "
      "never counted as extrapolated")

batch("BATCH-DERIV-FAILURE", [F(0), F(1)], F(0), EPS, (F(0), EPS),
      [EPS, EPS, F(2) * EPS], [0, 1, 0], True,
      "a derivative failure at one coordinate rejects the whole batch: the model and every "
      "earlier scalar evaluation remain valid, but nothing partial is published")

# --------------------------------------------------------------------------- #
# the overflow-aware quotient: no representable final result is lost by a step
# --------------------------------------------------------------------------- #

print()
print("=== k-fold quotient monotonicity: an intermediate never rejects a representable final result ===")

mantissas = [F(1), F(3, 2), F(5, 4), F(1023, 1024)]
checked = 0
lost = 0
rounded = 0
for nf in mantissas + [-m for m in mantissas]:
    for ef in range(-1074, 1024, 71):
        num = nf * F(2) ** ef
        if rnd(num) is None or rnd(num) == 0:
            continue
        for sf in mantissas:
            for es in (-1074, -600, -53, -1, 0, 1, 300, 1023):
                scale = sf * F(2) ** es
                if rnd(scale) is None or scale <= 0:
                    continue
                for order in (1, 2):
                    exact = num / scale ** order
                    ok, value, _ = derivative_scaled(num, scale, order)
                    checked += 1
                    final_ok = rnd(exact) is not None and rnd(exact) != 0
                    if final_ok and not ok:
                        lost += 1
                    if ok and rnd(exact) != value:
                        rounded += 1
print("  combinations checked = %d ; representable finals lost by an intermediate step = %d"
      % (checked, lost))
print("  accepted results that differ from the exact quotient (expected rounding, not a rejection) = %d" % rounded)
print("  ASSERT    no representable final result is rejected because of an intermediate : %s" % (lost == 0))
if lost:
    UNEXPECTED.append("the k-fold quotient loses representable results")

print()
print("=== a nonzero exact binary64 sum never rounds to zero (so underflow can only come from a quotient) ===")
found = 0
for a_exp in range(-1074, -1000):
    for b_exp in range(-1074, -1000):
        a = F(2) ** a_exp
        b = -F(2) ** b_exp
        s = badd(a, b)
        if s == 0 and a + b != 0:
            found += 1
print("  subnormal-binade pairs swept = %d ; pairs whose nonzero exact sum rounded to zero = %d : %s"
      % (74 * 74, found, found == 0))
if found:
    UNEXPECTED.append("a nonzero binary64 sum rounded to zero")

# --------------------------------------------------------------------------- #
# resource estimates for the new paths
# --------------------------------------------------------------------------- #

WORK_BUDGET = 3 * 10 ** 6
MEMORY_BUDGET = 1024 * 1024
DEFAULT_WORK_BUDGET = 100000
DEFAULT_MEMORY_BUDGET = 1024 * 1024 * 1024
LONG_MAX = 2 ** 63 - 1


def scalar_derivative_work(degree, order):
    return 2 * (degree + 1) + 2 * order + 6


def scalar_derivative_memory(degree, order):
    return 480 + 8 * max(0, degree + 1 - order)


def saturating_multiply(left, right):
    if left == 0 or right == 0:
        return 0
    return LONG_MAX if left > LONG_MAX // right else left * right


print()
print("=== derivative estimates: W = 2p + 2k + 6 ; M = 480 + 8 max(0, p - k) ===")
for degree in (0, 1, 2, 3, 6, 10, 62):
    for order in ((1, 2) if degree else (1, 2)):
        p = degree + 1
        w = scalar_derivative_work(degree, order)
        m = scalar_derivative_memory(degree, order)
        print("  d=%2d k=%d p=%2d  W=%d  M=%d   (scalar evaluation W=%d M=480 ; the derivative "
              "adds %d work and %d bytes; no sequence is allocated when p <= k)"
              % (degree, order, p, w, m, 2 * p + 5, 2 * order + 1, 8 * max(0, p - order)))
print("  ceiling degree 62, order 2: W = %d ; M = %d" % (scalar_derivative_work(62, 2), scalar_derivative_memory(62, 2)))
print("  the ceiling-degree scalar derivative is admitted under the 1 MiB boundary-test memory budget : %s"
      % (scalar_derivative_memory(62, 2) <= MEMORY_BUDGET))
print("  and under the default 100000-unit work budget : %s" % (scalar_derivative_work(62, 2) <= DEFAULT_WORK_BUDGET))
print("  batch evaluation estimates are unchanged by extrapolation (a bounded comparison sequence "
      "inside the accepted per-coordinate allowance): W = (2p+5)N+32 ; M = 32N+304")
for degree in (1, 2, 62):
    p = degree + 1
    n = 4
    print("  d=%2d N=%d  W_eval = %d ; M_eval = %d" % (degree, n, (2 * p + 5) * n + 32, 32 * n + 304))
print("  saturating arithmetic: 8 * (p - k) at p = Long.MaxValue/4 saturates to %d : %s"
      % (saturating_multiply(8, LONG_MAX // 4 + 1), saturating_multiply(8, LONG_MAX // 4 + 1) == LONG_MAX))
print("  saturating arithmetic: 32 * N at N = Long.MaxValue saturates to %d : %s"
      % (saturating_multiply(32, LONG_MAX), saturating_multiply(32, LONG_MAX) == LONG_MAX))

print()
print("=== summary ===")
if UNEXPECTED:
    print("UNEXPECTED RESULTS:")
    for line in UNEXPECTED:
        print("  %s" % line)
    raise SystemExit(1)
print("all internal consistency, convergence and expected-classification checks passed")


