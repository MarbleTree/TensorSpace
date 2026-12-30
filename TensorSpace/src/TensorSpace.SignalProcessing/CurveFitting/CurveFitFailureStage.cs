namespace TensorSpace.SignalProcessing.CurveFitting;

public enum CurveFitFailureStage
{
    InputValidation = 0,
    DegreeRejection = 1,
    InsufficientSamples = 2,
    ResourceBudget = 3,
    CoordinateNormalization = 4,
    Factorization = 5,
    SingularValueValidation = 6,
    RankRejection = 7,
    ConditionRejection = 8,
    LeastSquaresSolve = 9,
    CoefficientRecovery = 10,
    FittedEvaluation = 11,
    ResidualAssembly = 12,
    DiagnosticsPublication = 13,
    ResultPublication = 14,
    Cancellation = 15,
    TimeBudget = 16,

    // T7.2 P-11: appended only, so accepted ordinals 0..16 are unchanged.
    BackendDimensionLimit = 17,
    PolynomialDimensionOverflow = 18,
}
