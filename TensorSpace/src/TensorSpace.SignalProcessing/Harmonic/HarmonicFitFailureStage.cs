namespace TensorSpace.SignalProcessing.Harmonic;

public enum HarmonicFitFailureStage
{
    InputValidation = 0,
    InsufficientSamples = 1,
    DesignNormalization = 2,
    Factorization = 3,
    SingularValueValidation = 4,
    RankRejection = 5,
    ConditionRejection = 6,
    ObservationScaling = 7,
    PivotValidation = 8,
    LeastSquaresSolve = 9,
    CoefficientRecovery = 10,
    Reconstruction = 11,
    ResidualAssembly = 12,
    ComponentPublication = 13,
    ResultPublication = 14,
    Cancellation = 15,
    ResourceBudget = 16,
    TimeBudget = 17,
}
