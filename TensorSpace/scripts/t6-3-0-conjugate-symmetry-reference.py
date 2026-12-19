"""
T6.3.0 / T6.3.0-R1 independent reference generator for the F28 conjugate-symmetry
acceptance contract (TensorSpace).

Three oracles are evaluated for every fixture:

  1. oracle_exponent_only - the F28-invalid comparison still written in
     T6-FOURIER-CONTRACTS.md section 4 (exponent-only comparison of the residual
     against the tolerance). Reproduced so the divergence evidence is auditable.
  2. oracle_contract      - the replacement contract proposed by
     T6.3.0-NUMERICAL-REFINEMENT.md and corrected at T6.3.0-R1:
        dr    = fl(a.re - b.re)          ordinary rounded binary64 subtraction
        di    = fl(a.im + b.im)          ordinary rounded binary64 addition
        rho   = ComplexNorm(dr, di)      accepted scaled 2-norm, computed form
        sigma = max(|a.re|, |a.im|, |b.re|, |b.im|)
        tau   = fl(absTol + fl(relTol * sigma))
        accept iff rho <= tau in binary64 (inclusive boundary)
     Failure precedence is fixed and is the order used here: non-finite residual
     component, then non-finite rho, then non-finite tau, then the comparison.
  3. oracle_exact         - exact rational arithmetic (fractions.Fraction) over the
     MATHEMATICAL values of the finite inputs, i.e. the true relation
        sqrt(dr_exact^2 + di_exact^2) <= absTol + relTol * sigma
     with no rounding and no overflow. This is the exact mathematical acceptance,
     which is a DIFFERENT contract from the computed acceptance of oracle 2; the
     reference run reports every fixture where the two disagree and why.

Only oracle_contract is compared against oracle_exact; oracle_exponent_only exists
to demonstrate the defect. No production code is involved and no production helper
is used as an oracle.

Exact values are displayed to 40 significant digits with mpmath; the exact decisions
themselves are computed with Fraction and are therefore exact. The exponent-only
oracle uses exact binary-exponent extraction (math.frexp), not a logarithm.

Run:  python t6-3-0-conjugate-symmetry-reference.py
Exit: 0 when every fixture matches its predeclared expectation, 1 otherwise.
"""

import math
import sys
from fractions import Fraction

import mpmath

mpmath.mp.dps = 40

DBL_MAX = 1.7976931348623157e308
DBL_TRUE_MIN = 5e-324
U = 2.0 ** -53
C1 = 64.0

# F100 operands for the finite-exact-norm / computed-overflow fixtures, written as the
# binary64 values they denote and checked against their independently derived bit
# patterns (see section D12 of the run):
#   0x7fe00385c67dfe33 = sign 0, biased exponent 2046 (unbiased 1023), mantissa 0x00385c67dfe33
#   0x7febb471f800f2c7 = sign 0, biased exponent 2046 (unbiased 1023), mantissa 0xbb471f800f2c7
# Both are finite, below DBL_MAX and below the overflow-rounding threshold 2^1024 - 2^970.
NO3_DR = float.fromhex("0x1.00385c67dfe33p+1023")
NO3_DI = float.fromhex("0x1.bb471f800f2c7p+1023")


def bit_increment(x):
    return math.nextafter(x, math.inf)


def bit_decrement(x):
    return math.nextafter(x, -math.inf)


def ilogb(x):
    """Exact binary exponent (the C ILogB value), from the significand exponent.

    math.frexp returns abs(x) = m * 2**e with 0.5 <= m < 1 exactly, including for
    subnormals, so ILogB(x) = e - 1 is read off without any logarithm and without
    any rounding of the exponent. -1075 is the sentinel for ILogB(+/-0) = -Infinity.
    """
    if x == 0.0:
        return -1075
    if not math.isfinite(x):
        return 1024
    _, exponent = math.frexp(abs(x))
    return exponent - 1


def magnitude(re, im):
    """The accepted scaled 2-norm, exactly as the contract computes it."""
    a = abs(re)
    b = abs(im)
    if a == math.inf or b == math.inf:
        return math.inf
    if a >= b:
        large, small = a, b
    else:
        large, small = b, a
    if large == 0.0:
        return 0.0
    ratio = small / large
    return large * math.sqrt(1.0 + ratio * ratio)


def fmt(x):
    if x is None:
        return "n/a"
    if x == math.inf:
        return "+Inf"
    if x == -math.inf:
        return "-Inf"
    return "%r  (%s)" % (x, float.hex(x))


def exact_text(fraction):
    value = mpmath.mpf(fraction.numerator) / mpmath.mpf(fraction.denominator)
    return mpmath.nstr(value, 40)


def sqrt_text(fraction):
    """40-significant-digit square root of a nonnegative exact rational."""
    value = mpmath.mpf(fraction.numerator) / mpmath.mpf(fraction.denominator)
    return mpmath.nstr(mpmath.sqrt(value), 40)


def margin_text(rho_sq, tau):
    diff = rho_sq - tau * tau
    if diff == 0:
        return "exact margin rho^2 - tau^2 = 0 (boundary equality)"
    sign = "+" if diff > 0 else "-"
    return "exact margin rho^2 - tau^2 = %s2^%.1f" % (
        sign, math.log2(abs(diff.numerator)) - math.log2(diff.denominator))


class Pair:
    def __init__(self, a_re, a_im, b_re, b_im):
        self.re, self.im, self.bre, self.bim = a_re, a_im, b_re, b_im


def contract_pair(p, abs_tol, rel_tol):
    """The proposed contract, with the failure precedence fixed once and for all.

    Precedence (T6.3.0-R1, F95): non-finite residual component, then non-finite
    rho, then non-finite tau, then the binary64 comparison. The tolerance is never
    consulted before the residual has been established as representable, so a pair
    whose residual is not representable reports the residual operands.
    """
    dr = p.re - p.bre
    di = p.im + p.bim
    if not math.isfinite(dr) or not math.isfinite(di):
        return "FAIL nonrepresentable residual", None, None, None
    rho = magnitude(dr, di)
    if not math.isfinite(rho):
        return "FAIL nonrepresentable residual", rho, None, None
    sigma = max(abs(p.re), abs(p.im), abs(p.bre), abs(p.bim))
    term = rel_tol * sigma
    tau = abs_tol + term
    if not math.isfinite(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    return ("ACCEPT" if rho <= tau else "REJECT"), rho, sigma, tau


def contract_self(re, im, abs_tol, rel_tol):
    rho = abs(im)
    sigma = max(abs(re), abs(im))
    term = rel_tol * sigma
    tau = abs_tol + term
    if not math.isfinite(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    return ("ACCEPT" if rho <= tau else "REJECT"), rho, sigma, tau


def exponent_only_pair(p, abs_tol, rel_tol):
    """The superseded F28 rule, kept only to quantify the defect."""
    dr = p.re - p.bre
    di = p.im + p.bim
    if not math.isfinite(dr) or not math.isfinite(di):
        return "FAIL nonrepresentable residual", None, None, None
    rho = magnitude(dr, di)
    sigma = max(abs(p.re), abs(p.im), abs(p.bre), abs(p.bim))
    tau = abs_tol + rel_tol * sigma
    if math.isinf(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    if not math.isfinite(rho):
        return "FAIL nonrepresentable residual", rho, sigma, tau
    e_resid = max(ilogb(abs(dr)), ilogb(abs(di)))
    return ("ACCEPT" if e_resid <= ilogb(tau) else "REJECT"), rho, sigma, tau


def exponent_only_self(re, im, abs_tol, rel_tol):
    rho = abs(im)
    sigma = max(abs(re), abs(im))
    tau = abs_tol + rel_tol * sigma
    if math.isinf(tau):
        return "FAIL nonrepresentable tolerance", rho, sigma, None
    return ("ACCEPT" if ilogb(abs(im)) <= ilogb(tau) else "REJECT"), rho, sigma, tau


def exact_pair(p, abs_tol, rel_tol):
    """Exact mathematical relation over the mathematical values of the inputs."""
    dr = Fraction(p.re) - Fraction(p.bre)
    di = Fraction(p.im) + Fraction(p.bim)
    rho_sq = dr * dr + di * di
    sigma = max(abs(Fraction(p.re)), abs(Fraction(p.im)),
                abs(Fraction(p.bre)), abs(Fraction(p.bim)))
    tau = Fraction(abs_tol) + Fraction(rel_tol) * sigma
    return rho_sq, tau


def exact_self(re, im, abs_tol, rel_tol):
    rho_sq = Fraction(im) * Fraction(im)
    sigma = max(abs(Fraction(re)), abs(Fraction(im)))
    tau = Fraction(abs_tol) + Fraction(rel_tol) * sigma
    return rho_sq, tau


def exact_decision(rho_sq, tau):
    return "ACCEPT" if tau >= 0 and rho_sq <= tau * tau else "REJECT"


def disposition(decision):
    """A nonrepresentable-residual or nonrepresentable-tolerance failure rejects."""
    return "ACCEPT" if decision == "ACCEPT" else "REJECT"


def divergence_reason(dec, dr_exact, di_exact, dr_computed, di_computed):
    """Classify every computed-versus-exact disagreement."""
    if dec.startswith("FAIL nonrepresentable tolerance"):
        return "tolerance not representable"
    if dec.startswith("FAIL nonrepresentable residual"):
        return "residual not representable"
    if dr_exact != dr_computed or di_exact != di_computed:
        return "residual component rounded"
    return "rounding band of rho or tau"

FIXTURES = [
    ("B1", "exact equality at the boundary", "pair",
     (1.5, 0.0, -1.5, 0.0), 3.0, 0.0, "ACCEPT"),
    ("B2", "unequal values sharing one binary exponent (absolute tolerance)", "pair",
     (1.5, 0.0, -1.5, 0.0), bit_decrement(3.0), 0.0, "REJECT"),
    ("B3", "unequal values sharing one binary exponent (relative tolerance)", "pair",
     (1.5, 0.0, -1.5, 0.0), 0.0, bit_decrement(2.0), "REJECT"),
    ("B4", "one ULP above the acceptance boundary", "pair",
     (1.5, 0.0, -(1.5 + 2.0 ** -51), 0.0), 3.0, 0.0, "REJECT"),
    ("B5", "one ULP below the acceptance boundary", "pair",
     (1.5, 0.0, -1.5, 0.0), bit_increment(3.0), 0.0, "ACCEPT"),
    ("B6", "boundary equality with a nonzero scale", "pair",
     (0.5, 0.0, -0.5, 0.0), 1.0, 0.0, "ACCEPT"),
    ("Z1", "zero residual, zero tolerance", "pair",
     (3.0, -4.0, 3.0, 4.0), 0.0, 0.0, "ACCEPT"),
    ("Z2", "signed-zero residual and zero scale", "pair",
     (-0.0, 0.0, 0.0, -0.0), 0.0, 0.0, "ACCEPT"),
    ("Z3", "nonzero residual, zero tolerance", "pair",
     (1.0, 0.0, -1.0, 0.0), 0.0, 0.0, "REJECT"),
    ("S1", "subnormal residual at boundary equality", "pair",
     (DBL_TRUE_MIN, 0.0, -DBL_TRUE_MIN, 0.0), 0.0, 2.0, "ACCEPT"),
    ("S2", "subnormal relative-tolerance term flushed to zero", "pair",
     (DBL_TRUE_MIN, 0.0, -DBL_TRUE_MIN, 0.0), 0.0, DBL_TRUE_MIN, "REJECT"),
    ("S3", "subnormal absolute tolerance at equality", "pair",
     (DBL_TRUE_MIN, 0.0, 0.0, 0.0), DBL_TRUE_MIN, 0.0, "ACCEPT"),
    ("S4", "subnormal absolute tolerance one ULP short", "pair",
     (1e-323, 0.0, 0.0, 0.0), DBL_TRUE_MIN, 0.0, "REJECT"),
    ("X1", "maximum finite components, exactly symmetric", "pair",
     (DBL_MAX, 0.0, DBL_MAX, 0.0), 0.0, 0.0, "ACCEPT"),
    ("X2", "overflowing residual component", "pair",
     (DBL_MAX, 0.0, -DBL_MAX, 0.0), DBL_MAX, 0.0,
     "FAIL nonrepresentable residual"),
    ("X3", "overflowing imaginary component from finite operands", "pair",
     (1.4381545078898526e+308, 1.4381545078898526e+308,
      1.4381545078898526e+308, 1.4381545078898526e+308), DBL_MAX, 0.0,
     "FAIL nonrepresentable residual"),
    ("X4", "overflowing residual with zero tolerance", "pair",
     (DBL_MAX, DBL_MAX, -DBL_MAX, -DBL_MAX), 0.0, 0.0,
     "FAIL nonrepresentable residual"),
    ("X5", "overflowing tolerance expression, exact relation would accept", "pair",
     (DBL_MAX, 0.0, DBL_MAX, 0.0), DBL_MAX, 2.0, "FAIL nonrepresentable tolerance"),
    ("X6", "tolerance saturates without overflow", "pair",
     (1.0, 0.0, -1.0, 0.0), DBL_MAX, 2.0, "ACCEPT"),
    ("P1", "DC bin with exactly zero imaginary part", "self",
     (8.0, 0.0), 0.0, 0.0, "ACCEPT"),
    ("P2", "DC bin with nonzero imaginary part and zero tolerance", "self",
     (8.0, 1e-6), 0.0, 0.0, "REJECT"),
    ("P3", "Nyquist bin one ULP above the boundary", "self",
     (1.5, 3.0 + 2.0 ** -51), 3.0, 0.0, "REJECT"),
    ("P4", "Nyquist bin at boundary equality", "self",
     (1.5, 3.0), 3.0, 0.0, "ACCEPT"),
    ("P5", "Nyquist bin with a relative tolerance", "self",
     (1.5, 3.0), 0.0, 2.0, "ACCEPT"),
    ("P6", "self-paired bin with relTol = 1 (vacuous check)", "self",
     (1.5, 3.0), 0.0, 1.0, "ACCEPT"),
    ("CR1", "residual component rounded, computed boundary equality", "pair",
     (3.0, 0.0, -(2.0 ** -52), 0.0), 3.0, 0.0, "ACCEPT"),
    ("CR2", "same rounded pair, one ULP below the boundary", "pair",
     (3.0, 0.0, -(2.0 ** -52), 0.0), bit_decrement(3.0), 0.0, "REJECT"),
    ("NO1", "both residual components finite, two-component norm overflows", "pair",
     (1.3e308, 1.3e308, 0.0, 0.0), DBL_MAX, 0.0,
     "FAIL nonrepresentable residual"),
    ("NO2", "both residual components finite, two-component norm stays finite", "pair",
     (1.2e308, 1.2e308, 0.0, 0.0), DBL_MAX, 0.0, "ACCEPT"),
    ("PY1", "ordinary 3-4-5 pair at boundary equality", "pair",
     (3.0, 4.0, 0.0, 0.0), 5.0, 0.0, "ACCEPT"),
    ("PY2", "ordinary 4-3-5 pair one ULP below the boundary", "pair",
     (4.0, 3.0, 0.0, 0.0), bit_decrement(5.0), 0.0, "REJECT"),
    ("PY3", "ordinary 3-(-4)-5 pair, sign of the imaginary component", "pair",
     (3.0, -4.0, 0.0, 0.0), 5.0, 0.0, "ACCEPT"),
    ("SN1", "two-component subnormal residual, computed norm loses the second component", "pair",
     (DBL_TRUE_MIN, DBL_TRUE_MIN, 0.0, 0.0), DBL_TRUE_MIN, 0.0, "ACCEPT"),
    ("NO3", "finite components below the rounding threshold, scaled norm overflows, exact norm representable", "pair",
     (NO3_DR, NO3_DI, 0.0, 0.0), DBL_MAX, 0.0,
     "FAIL nonrepresentable residual"),
    ("NO4", "residual and tolerance both overflow, residual classification takes precedence", "pair",
     (NO3_DR, NO3_DI, 0.0, 0.0), DBL_MAX, 2.0,
     "FAIL nonrepresentable residual"),
]

OUTPUT_FIXTURES = [
    ("E1", "boundary equality at the output bound", 8, 1.0 / 8, 8.0, 4, "equal", "ACCEPT"),
    ("E2", "one ULP above the output bound", 8, 1.0 / 8, 8.0, 4, "above", "REJECT"),
    ("E3", "one ULP below the output bound", 8, 1.0 / 8, 8.0, 4, "below", "ACCEPT"),
    ("E4", "zero scale: bound is +0.0, observed zero", 8, 1.0 / 8, 0.0, 4, "zero", "ACCEPT"),
    ("E5", "zero scale: smallest subnormal observed", 8, 1.0 / 8, 0.0, 4, "minsub", "REJECT"),
    ("E6", "subnormal bound at equality", 8, 1.0 / 8, 1e-310, 4, "equal", "ACCEPT"),
    ("E7", "subnormal bound one ULP above", 8, 1.0 / 8, 1e-310, 4, "above", "REJECT"),
    ("E8", "non-finite scale from finite components", 8, 1.0 / 8,
     magnitude(DBL_MAX, DBL_MAX), 4, "any", "FAIL nonrepresentable threshold"),
]


def output_bound(n, alpha_i, scale_max, stages):
    """The mandated evaluation order ((C1*u)*L)*(|alpha_i|*N)*M.

    C1*u = 2^-47 is exact, L <= 31, and |alpha_i|*N <= N*(1+u) <= 2^29*(1+u), so the
    product is at most 2^-47*31*2^29*(1+u)*M and can never overflow for finite M.
    """
    factor = (C1 * U) * stages
    grouped = abs(alpha_i) * n
    return (factor * grouped) * scale_max


def observed_imaginary(kind, bound):
    if kind == "equal":
        return bound
    if kind == "above":
        return bit_increment(bound)
    if kind == "below":
        return bit_decrement(bound)
    if kind == "zero":
        return 0.0
    if kind == "minsub":
        return DBL_TRUE_MIN
    return 1.0


def ceiling_to_power_of_two(value):
    return 1 << (value - 1).bit_length()


def w_path_radix2(n):
    return n * ((n - 1).bit_length() + 3)


def w_path_bluestein(n):
    m = ceiling_to_power_of_two(2 * n - 1)
    levels = (m - 1).bit_length()          # ceil(log2 m), exact for m a power of two
    return 3 * m * (levels + 1) + 4 * n + 3 * m + 4


def reconstruction_work(n, path):
    return (w_path_radix2(n) if path == "radix2" else w_path_bluestein(n)) + 9 * n


def reconstruction_memory(n, path):
    if path == "radix2":
        return 24 * n + 1024
    m = ceiling_to_power_of_two(2 * n - 1)
    return 40 * n + 32 * m + 1024


def checkpoint_count(n):
    return 3 * n + n // 2 + 5


def inverse_dft(coeffs):
    """Independent naive inverse DFT at 40 significant digits (no production code)."""
    n = len(coeffs)
    out = []
    for j in range(n):
        re = mpmath.mpf(0)
        im = mpmath.mpf(0)
        for k in range(n):
            c_re, c_im = coeffs[k]
            theta = 2 * mpmath.pi * (mpmath.mpf(j * k) / n)
            cr, ci = mpmath.cos(theta), mpmath.sin(theta)
            re += mpmath.mpf(c_re) * cr - mpmath.mpf(c_im) * ci
            im += mpmath.mpf(c_re) * ci + mpmath.mpf(c_im) * cr
        out.append((re / n, im / n))
    return out

def main():
    unexpected = []
    print("T6.3.0 / T6.3.0-R1 F28 conjugate-symmetry reference output")
    print("generated by t6-3-0-conjugate-symmetry-reference.py "
          "(Python %s, IEEE binary64)" % sys.version.split()[0])
    print("DBL_MAX = %r  (%s) ; DBL_TRUE_MIN = %r  (%s) ; u = 2^-53 ; C1 = 64"
          % (DBL_MAX, float.hex(DBL_MAX), DBL_TRUE_MIN, float.hex(DBL_TRUE_MIN)))
    print()

    divergences = []
    exponent_only_wrong = []

    print("== A. Pair and self-paired fixtures ==")
    for name, title, kind, payload, abs_tol, rel_tol, expected in FIXTURES:
        print("--- %s %s" % (name, title))
        if kind == "pair":
            p = Pair(*payload)
            dec, rho, sigma, tau = contract_pair(p, abs_tol, rel_tol)
            e_dec, _, _, _ = exponent_only_pair(p, abs_tol, rel_tol)
            rho_sq, tau_exact = exact_pair(p, abs_tol, rel_tol)
            x_dec = exact_decision(rho_sq, tau_exact)
            dr = p.re - p.bre
            di = p.im + p.bim
            print("    a / b              = (%s, %s) / (%s, %s)"
                  % (fmt(p.re), fmt(p.im), fmt(p.bre), fmt(p.bim)))
            print("    absTol / relTol    = %s / %s" % (fmt(abs_tol), fmt(rel_tol)))
            print("    computed dr / di   = %s / %s" % (fmt(dr), fmt(di)))
            print("    exact dr / di      = %s / %s"
                  % (exact_text(Fraction(p.re) - Fraction(p.bre)),
                     exact_text(Fraction(p.im) + Fraction(p.bim))))
            print("    rho / sigma / tau  = %s / %s / %s"
                  % (fmt(rho), fmt(sigma), fmt(tau)))
            if rho is not None and math.isfinite(rho):
                print("    ILogB(rho) / ILogB(tau) = %d / %d"
                      % (ilogb(rho),
                         ilogb(tau) if tau is not None and math.isfinite(tau) else -1075))
            print("    exact rho^2 / tau  = %s / %s" % (exact_text(rho_sq), exact_text(tau_exact)))
        else:
            re, im = payload
            dec, rho, sigma, tau = contract_self(re, im, abs_tol, rel_tol)
            e_dec, _, _, _ = exponent_only_self(re, im, abs_tol, rel_tol)
            rho_sq, tau_exact = exact_self(re, im, abs_tol, rel_tol)
            x_dec = exact_decision(rho_sq, tau_exact)
            print("    re / im            = %s / %s" % (fmt(re), fmt(im)))
            print("    absTol / relTol    = %s / %s" % (fmt(abs_tol), fmt(rel_tol)))
            print("    computed rho       = %s" % fmt(abs(im)))
            print("    rho / sigma / tau  = %s / %s / %s" % (fmt(rho), fmt(sigma), fmt(tau)))
            print("    ILogB(rho) / ILogB(tau) = %d / %d"
                  % (ilogb(abs(im)),
                     ilogb(tau) if tau is not None and math.isfinite(tau) else -1075))
            print("    exact rho^2 / tau  = %s / %s" % (exact_text(rho_sq), exact_text(tau_exact)))
        print("    %s" % margin_text(rho_sq, tau_exact))
        print("    exponent-only test = %s" % e_dec)
        print("    contract decision  = %s" % dec)
        print("    exact-rational     = %s" % x_dec)
        if disposition(dec) != disposition(x_dec):
            if kind == "pair":
                reason = divergence_reason(
                    dec, Fraction(p.re) - Fraction(p.bre),
                    Fraction(p.im) + Fraction(p.bim), dr, di)
            else:
                reason = divergence_reason(dec, Fraction(0), Fraction(0), 0.0, 0.0)
            divergences.append((name, dec, x_dec, reason))
        if e_dec != dec:
            exponent_only_wrong.append(name)
        if dec != expected:
            print("    !! expected %s, observed %s" % (expected, dec))
            unexpected.append((name, expected, dec))
        print()

    print("== B. Fixtures where the exponent-only comparison decides differently ==")
    print("    %s" % ", ".join(exponent_only_wrong))
    print("    count = %d of %d fixtures" % (len(exponent_only_wrong), len(FIXTURES)))
    print()

    print("== C. Computed acceptance versus exact mathematical acceptance ==")
    for name, dec, x_dec, reason in divergences:
        print("    %s: contract %s, exact %s, reason %s" % (name, dec, x_dec, reason))
    print("    count = %d of %d fixtures" % (len(divergences), len(FIXTURES)))
    print("    No universal relative divergence band is claimed: the classes above are")
    print("    the observed ones, and the computed and exact relations are separate")
    print("    contracts.")
    print()

    print("== D. Counterexamples raised by the F94-F97 review ==")
    print("    D1 (Sterbenz misuse) 3.0 - 2^-52 = %r (%s); exact value = %s"
          % (3.0 - 2.0 ** -52, float.hex(3.0 - 2.0 ** -52),
             exact_text(Fraction(3) - Fraction(1, 2 ** 52))))
    print("       Sterbenz needs y/2 <= x <= 2y; the operands 3 and 2^-52 are a ratio of")
    print("       2^-52/3, so the lemma does not apply and the subtraction is rounded.")
    print("    D2 (Sterbenz misuse) 1.0 - 2^-53 = %r (%s); exact value = %s"
          % (1.0 - 2.0 ** -53, float.hex(1.0 - 2.0 ** -53),
             exact_text(Fraction(1) - Fraction(1, 2 ** 53))))
    print("    D3 (component rounding) CR1: computed dr = %r, exact dr = %s"
          % (3.0 - (-(2.0 ** -52)), exact_text(Fraction(3) + Fraction(1, 2 ** 52))))
    print("       computed rho = 3.0 = tau -> ACCEPT; exact rho > tau -> REJECT.")
    print("    D4 (scaled-norm claim) large = DBL_MAX, small = +0.0:")
    print("       large > DBL_MAX/sqrt(2) = %r, yet the norm is %r (finite, representable)."
          % (DBL_MAX / math.sqrt(2.0), magnitude(DBL_MAX, 0.0)))
    print("       The final multiplication overflows only above %s; the band between that"
          % exact_text(Fraction(2 ** 1024 - 2 ** 970)))
    print("       threshold and DBL_MAX is one ulp wide and is not claimed to contain only")
    print("       unrepresentable exact norms.")
    print("    D5 (norm overflow) NO1: dr = di = 1.3e308 are finite, magnitude = %r"
          % magnitude(1.3e308, 1.3e308))
    print("       exact norm^2 = %s > DBL_MAX^2 = %s"
          % (exact_text(Fraction(1.3e308) * Fraction(1.3e308) * 2),
             exact_text(Fraction(DBL_MAX) * Fraction(DBL_MAX))))
    print("    D6 (3-4-5) PY1: magnitude(3, 4) = %r (%s), exact 5"
          % (magnitude(3.0, 4.0), float.hex(magnitude(3.0, 4.0))))
    print("       ratio = 0.75, 1 + ratio^2 = 1.5625, sqrt = 1.25, 4 * 1.25 = 5: every step")
    print("       is exact, so the scaled form reproduces the exact norm bitwise.")
    print("    D7 (checkpoint inventory) the listed T6.3 passes sum to 3N + floor(N/2) + 5,")
    print("       not 5N + floor(N/2) + 5: input validation N, input copy N, symmetry")
    print("       floor(N/2) + 1, output normalization N, and four constant checkpoints.")
    print("    D8 (length one) N = 1 has one self-paired bin, the DC bin; Nyquist is defined")
    print("       only for even N >= 2, so 'DC and Nyquist coincide' is wrong wording.")
    print("    D9 (magnitude convention) M for the element (DBL_MAX, DBL_MAX) is the complex")
    print("       modulus %r, not the component maximum %r."
          % (magnitude(DBL_MAX, DBL_MAX), DBL_MAX))
    print("    D10 (failure precedence) the reference previously tested the tolerance before")
    print("        the residual norm; the contract order is residual, then norm, then")
    print("        tolerance, then the comparison.")
    print("    D11 (two-component subnormal norm) SN1: dr = di = s = DBL_TRUE_MIN, absTol = s, relTol = 0.")
    print("       computed rho = magnitude(s, s) = %r (%s) = s, because s * sqrt(2) rounds back to"
          % (magnitude(DBL_TRUE_MIN, DBL_TRUE_MIN), float.hex(magnitude(DBL_TRUE_MIN, DBL_TRUE_MIN))))
    print("       the single subnormal s; sigma = s and tau = s, so rho <= tau is boundary equality")
    print("       and the computed contract ACCEPTS.")
    print("       exact rho^2 = 2 s^2 = %s > tau^2 = s^2 = %s, so the exact mathematical norm"
          % (exact_text(Fraction(2) * Fraction(DBL_TRUE_MIN) * Fraction(DBL_TRUE_MIN)),
             exact_text(Fraction(DBL_TRUE_MIN) * Fraction(DBL_TRUE_MIN))))
    print("       sqrt(2) * s = %s exceeds tau = s = %s and the exact relation REJECTS."
          % (sqrt_text(Fraction(2) * Fraction(DBL_TRUE_MIN) * Fraction(DBL_TRUE_MIN)),
             exact_text(Fraction(DBL_TRUE_MIN))))
    print("       This is a divergence in the rounding band of rho at the subnormal end: the scaled")
    print("       form cannot represent sqrt(2) * s at all, so the second component is lost.")
    print("    D12 (finite exact norm, computed overflow) NO3: dr = %r (%s), di = %r (%s)"
          % (NO3_DR, float.hex(NO3_DR), NO3_DI, float.hex(NO3_DI)))
    print("       independently derived bit patterns 0x7fe00385c67dfe33 and 0x7febb471f800f2c7:")
    print("       sign 0, biased exponent field 2046 (unbiased 1023), mantissas 0x00385c67dfe33")
    print("       and 0xbb471f800f2c7. Both operands are finite, below DBL_MAX and below the")
    print("       overflow-rounding threshold 2^1024 - 2^970 = %s."
          % exact_text(Fraction(2 ** 1024 - 2 ** 970)))
    print("       exact rho^2 = dr^2 + di^2 = %s <= DBL_MAX^2 = %s, so the exact norm"
          % (exact_text(Fraction(NO3_DR) * Fraction(NO3_DR) + Fraction(NO3_DI) * Fraction(NO3_DI)),
             exact_text(Fraction(DBL_MAX) * Fraction(DBL_MAX))))
    print("       %s is representable, about 0.49 ulp below DBL_MAX at ulp 2^971 = %s."
          % (sqrt_text(Fraction(NO3_DR) * Fraction(NO3_DR) + Fraction(NO3_DI) * Fraction(NO3_DI)),
             exact_text(Fraction(2) ** 971)))
    print("       The accepted scaled norm nevertheless gives magnitude(dr, di) = %r, so the"
          % magnitude(NO3_DR, NO3_DI))
    print("       contract rejects the pair with the nonrepresentable-residual classification.")
    print("    D13 (simultaneous residual and tolerance overflow) NO4: the same dr and di against")
    print("       the same zero partner, with absTol = DBL_MAX and relTol = 2. sigma = %r, so"
          % max(abs(NO3_DR), abs(NO3_DI)))
    print("       relTol * sigma = %r and tau = absTol + relTol * sigma = %r are both +Inf, while"
          % (2.0 * max(abs(NO3_DR), abs(NO3_DI)), DBL_MAX + 2.0 * max(abs(NO3_DR), abs(NO3_DI))))
    print("       rho = magnitude(dr, di) = %r is already non-finite. The residual is established"
          % magnitude(NO3_DR, NO3_DI))
    print("       before the tolerance is consulted, so the reported failure is the nonrepresentable")
    print("       residual and never the nonrepresentable tolerance.")
    print()
    print("== E. Comparison counts per transform length ==")
    for n in (1, 2, 3, 7, 8, 9, 2 ** 29):
        total = n // 2 + 1
        selfs = 1 if n % 2 == 1 else 2
        pairs = total - selfs
        print("    N = %-12d pairs = %d  self-paired = %d  comparisons = %d"
              % (n, pairs, selfs, total))
    print("    floor(N/2) + 1 for every length. Odd lengths have the DC bin only; the")
    print("    Nyquist bin exists only for even N >= 2, so N = 1 has one self-paired bin")
    print("    (DC) and no Nyquist bin.")
    print()

    print("== F. Output imaginary-residual acceptance fixtures ==")
    for name, title, n, alpha, scale_max, stages, obs_kind, expected in OUTPUT_FIXTURES:
        bound = output_bound(n, alpha, scale_max, stages)
        observed = observed_imaginary(obs_kind, bound)
        if not math.isfinite(bound):
            dec = "FAIL nonrepresentable threshold"
        else:
            dec = "ACCEPT" if observed <= bound else "REJECT"
        naive = (C1 * U * stages) * abs(alpha) * n * scale_max
        print("--- %s %s" % (name, title))
        print("    N = %d, L(N) = %d, |alpha_i| = %s, M = %s"
              % (n, stages, fmt(alpha), fmt(scale_max)))
        print("    E_imag = ((C1*u)*L)*(|alpha_i|*N)*M = %r  (%s)"
              % (bound, float.hex(bound) if math.isfinite(bound) else "non-finite"))
        print("    observed imaginary magnitude = %r" % observed)
        print("    decision = %s" % dec)
        print("    naive order (C1*u*L)*(|alpha_i|*N)*M = %r" % naive)
        if dec != expected:
            print("    !! expected %s, observed %s" % (expected, dec))
            unexpected.append((name, expected, dec))
        print()

    print("    Overflow-safe ordering check at the largest admissible length:")
    n_max = 2 ** 29
    stages_max = n_max.bit_length()       # ceil(log2 (N + 1)) for the radix-2 model
    ordered = ((C1 * U) * stages_max) * (1.0 * n_max) * DBL_MAX
    grouped_first = (DBL_MAX * n_max) * ((C1 * U) * stages_max)
    print("    N = 2^29, L = %d, alpha = 1, M = DBL_MAX" % stages_max)
    print("      mandated order  = %r (finite)" % ordered)
    print("      M * N formed first = %r" % grouped_first)
    print("      bound <= DBL_MAX for every finite M because C1*u = 2^-47, L <= 31 and")
    print("      |alpha_i|*N <= 2^29*(1+u), so 2^-47*31*2^29*(1+u) < 1.")
    print()

    print("== G. Budget-boundary fixtures for T6.3 (predeclared literals) ==")
    for n, path in ((8, "radix2"), (65536, "radix2"), (1023, "bluestein"),
                    (1, "radix2"), (2 ** 29, "radix2")):
        work = reconstruction_work(n, path)
        memory = reconstruction_memory(n, path)
        m_internal = (ceiling_to_power_of_two(2 * n - 1)
                      if path == "bluestein" else n)
        print("--- N = %d, %s path" % (n, path))
        print("    W = W_path(N) + 9N = %d work units; the budget equal to it is"
              % work)
        print("      admitted and one unit below (%d) is rejected" % (work - 1))
        print("      W_path = %d, 9N = %d" % (work - 9 * n, 9 * n))
        print("    memory = %s bytes; accepted at equality, rejected one byte below"
              % ("24N + 1024" if path == "radix2" else "40N + 32m + 1024"))
        print("      = %d bytes (m = %d)" % (memory, m_internal))
        print("    checkpoint observer invocations = 3N + floor(N/2) + 5 = %d"
              % checkpoint_count(n))
        print("      input validation %d, input copy %d, symmetry %d, output normalization"
              % (n, n, n // 2 + 1))
        print("      %d, four constant checkpoints" % n)
        print()

    print("== H. Approximate symmetry: input acceptance passes, output acceptance fails ==")
    n = 8
    spectrum = [(8.0, 0.0), (2.0, 3.0), (0.0, 0.0), (0.0, 0.0),
                (1.0, 0.0), (0.0, 0.0), (0.0, 0.0), (2.0, -3.0)]
    abs_tol = 1e-5
    alpha = 1.0 / n
    stages = math.ceil(math.log2(n + 1))
    scale_max = max(magnitude(re, im) for re, im in spectrum)
    e_imag = output_bound(n, alpha, scale_max, stages)
    print("    N = %d, L(N) = %d, M = %g, alpha = %g, C1 = 64, u = 2^-53"
          % (n, stages, scale_max, alpha))
    print("    output imaginary acceptance bound E_imag = %r" % e_imag)
    print("    input symmetry tolerance absTol = %g, relTol = 0" % abs_tol)
    for delta in (0.0, 1e-13, 1e-6):
        perturbed = list(spectrum)
        perturbed[7] = (2.0, -3.0 + delta)
        worst = 0.0
        for k in range(1, n // 2 + 1):
            a_re, a_im = perturbed[k]
            b_re, b_im = perturbed[n - k]
            worst = max(worst, magnitude(a_re - b_re, a_im + b_im))
        imag = max(abs(v) for _, v in inverse_dft(perturbed))
        imag_text = mpmath.nstr(imag, 12)
        print("    delta = %g" % delta)
        print("      max input symmetry residual rho = %r" % worst)
        print("      input acceptance  rho <= absTol = %s"
              % ("PASS" if worst <= abs_tol else "FAIL"))
        print("      independent naive inverse-DFT max imaginary = %s" % imag_text)
        print("      output acceptance max imag <= E_imag = %s"
              % ("PASS" if imag <= mpmath.mpf(e_imag) else "FAIL"))
    print()

    if unexpected:
        print("UNEXPECTED RESULTS: %d" % len(unexpected))
        for name, expected, observed in unexpected:
            print("    %s expected %s observed %s" % (name, expected, observed))
        return 1
    print("All fixtures match their predeclared expectations.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
