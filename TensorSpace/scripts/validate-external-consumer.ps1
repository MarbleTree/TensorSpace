param(
	[switch]$KeepArtifacts
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("TensorSpace-NuGet-Consumer-" + [Guid]::NewGuid().ToString('N'))
$packageFeed = Join-Path $temporaryRoot 'feed'
$packageCache = Join-Path $temporaryRoot 'packages-cache'
$consumerRoot = Join-Path $temporaryRoot 'consumer'

function Invoke-Dotnet([string[]]$Arguments) {
	& dotnet @Arguments
	if ($LASTEXITCODE -ne 0) {
		throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
	}
}

function Assert-PackageMetadata([string]$PackagePath, [string]$ExpectedId, [hashtable]$ExpectedDependencies) {
	$archive = [System.IO.Compression.ZipFile]::OpenRead($PackagePath)
	try {
		$entries = @($archive.Entries | ForEach-Object { $_.FullName })
		if ($entries -notcontains 'README.md') {
			throw "$ExpectedId package does not contain its README.md."
		}
		if (-not ($entries | Where-Object { $_ -match '^lib/net10\.0/[^/]+\.dll$' })) {
			throw "$ExpectedId package does not contain a net10.0 library."
		}
		$libraryTargetFrameworks = @($entries | Where-Object { $_ -match '^lib/[^/]+/[^/]+\.dll$' } | ForEach-Object { ($_ -split '/')[1] } | Sort-Object -Unique)
		if (($libraryTargetFrameworks -join ',') -ne 'net10.0') {
			throw "$ExpectedId package contains unexpected library target frameworks: $($libraryTargetFrameworks -join ',')."
		}

		$nuspecEntry = $archive.Entries | Where-Object { $_.FullName -match '\.nuspec$' } | Select-Object -First 1
		if ($null -eq $nuspecEntry) {
			throw "$ExpectedId package has no nuspec."
		}
		$reader = [System.IO.StreamReader]::new($nuspecEntry.Open())
		try {
			[xml]$nuspec = $reader.ReadToEnd()
		}
		finally {
			$reader.Dispose()
		}

		$metadata = $nuspec.package.metadata
		if ($metadata.id -ne $ExpectedId) {
			throw "Expected package ID $ExpectedId; found $($metadata.id)."
		}
		if ($metadata.version -ne '1.0.0') {
			throw "$ExpectedId package version must be 1.0.0; found $($metadata.version)."
		}
		$actualDependencies = @{}
		foreach ($dependency in $nuspec.SelectNodes("//*[local-name()='dependency']")) {
			$dependencyId = [string]$dependency.id
			$dependencyVersion = [string]$dependency.version
			if ([string]::IsNullOrWhiteSpace($dependencyVersion)) {
				throw "$ExpectedId package dependency $dependencyId has no version requirement."
			}
			if ($actualDependencies.ContainsKey($dependencyId) -and $actualDependencies[$dependencyId] -ne $dependencyVersion) {
				throw "$ExpectedId package declares conflicting version requirements for $dependencyId."
			}
			$actualDependencies[$dependencyId] = $dependencyVersion
		}
		$dependencyIdDifferences = @(Compare-Object -ReferenceObject @($ExpectedDependencies.Keys | Sort-Object) -DifferenceObject @($actualDependencies.Keys | Sort-Object))
		if ($dependencyIdDifferences.Count -gt 0) {
			throw "$ExpectedId package dependency IDs differ from expectation: actual [$(@($actualDependencies.Keys | Sort-Object) -join ',')], expected [$(@($ExpectedDependencies.Keys | Sort-Object) -join ',')]."
		}
		foreach ($dependencyId in $ExpectedDependencies.Keys) {
			if ($actualDependencies[$dependencyId] -ne $ExpectedDependencies[$dependencyId]) {
				throw "$ExpectedId package dependency $dependencyId has version requirement '$($actualDependencies[$dependencyId])'; expected '$($ExpectedDependencies[$dependencyId])'."
			}
			if ($dependencyId -match '(?i)finance|trading|market|aetherion') {
				throw "$ExpectedId package has an unexpected domain-specific dependency: $dependencyId."
			}
		}
		$dependencySummary = @($actualDependencies.Keys | Sort-Object | ForEach-Object { "$_=$($actualDependencies[$_])" }) -join ','
		Write-Output "PACKAGE ${ExpectedId}: target=net10.0; README included; dependencies=$dependencySummary"
	}
	finally {
		$archive.Dispose()
	}
}

try {
	New-Item -ItemType Directory -Path $packageFeed, $packageCache, $consumerRoot -Force | Out-Null
	Add-Type -AssemblyName System.IO.Compression.FileSystem

	$coreProject = Join-Path (Join-Path (Join-Path $repositoryRoot 'src') 'TensorSpace.Core') 'TensorSpace.Core.csproj'
	$signalProject = Join-Path (Join-Path (Join-Path $repositoryRoot 'src') 'TensorSpace.SignalProcessing') 'TensorSpace.SignalProcessing.csproj'
	$jsonProject = Join-Path (Join-Path (Join-Path $repositoryRoot 'src') 'TensorSpace.Serialization.Json') 'TensorSpace.Serialization.Json.csproj'
	Invoke-Dotnet @('pack', $coreProject, '-c', 'Release', '-o', $packageFeed)
	Invoke-Dotnet @('pack', $signalProject, '-c', 'Release', '-o', $packageFeed)
	Invoke-Dotnet @('pack', $jsonProject, '-c', 'Release', '-o', $packageFeed)

	$corePackage = Join-Path $packageFeed 'TensorSpace.Core.1.0.0.nupkg'
	$signalPackage = Join-Path $packageFeed 'TensorSpace.SignalProcessing.1.0.0.nupkg'
	$jsonPackage = Join-Path $packageFeed 'TensorSpace.Serialization.Json.1.0.0.nupkg'
	foreach ($package in @($corePackage, $signalPackage, $jsonPackage)) {
		if (-not (Test-Path -LiteralPath $package)) {
			throw "Expected packed package is missing: $package"
		}
	}

	$coreDependencies = @{}
	$signalDependencies = @{
		'TensorSpace.Core' = '1.0.0'
		'MathNet.Numerics' = '5.0.0'
	}
	$jsonDependencies = @{
		'TensorSpace.SignalProcessing' = '1.0.0'
	}
	Assert-PackageMetadata -PackagePath $corePackage -ExpectedId 'TensorSpace.Core' -ExpectedDependencies $coreDependencies
	Assert-PackageMetadata -PackagePath $signalPackage -ExpectedId 'TensorSpace.SignalProcessing' -ExpectedDependencies $signalDependencies
	Assert-PackageMetadata -PackagePath $jsonPackage -ExpectedId 'TensorSpace.Serialization.Json' -ExpectedDependencies $jsonDependencies

	$globalPackagesOutput = & dotnet nuget locals global-packages --list
	if ($LASTEXITCODE -ne 0) {
		throw 'Unable to locate the NuGet global package cache.'
	}
	$globalPackagesRoot = ($globalPackagesOutput -split ': ', 2)[1].Trim()
	$mathNetPackage = Join-Path (Join-Path (Join-Path $globalPackagesRoot 'mathnet.numerics') '5.0.0') 'mathnet.numerics.5.0.0.nupkg'
	if (-not (Test-Path -LiteralPath $mathNetPackage)) {
		Invoke-Dotnet @('restore', $signalProject)
	}
	if (-not (Test-Path -LiteralPath $mathNetPackage)) {
		throw "MathNet.Numerics 5.0.0 was not restored to the global package cache: $mathNetPackage"
	}
	Copy-Item -LiteralPath $mathNetPackage -Destination $packageFeed

	$consumerProject = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
	<OutputType>Exe</OutputType>
	<TargetFramework>net10.0</TargetFramework>
	<ImplicitUsings>enable</ImplicitUsings>
	<Nullable>enable</Nullable>
	<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
	<PackageReference Include="TensorSpace.Core" Version="1.0.0" />
	<PackageReference Include="TensorSpace.SignalProcessing" Version="1.0.0" />
	<PackageReference Include="TensorSpace.Serialization.Json" Version="1.0.0" />
  </ItemGroup>
</Project>
'@
	Set-Content -LiteralPath (Join-Path $consumerRoot 'ExternalConsumer.csproj') -Value $consumerProject -Encoding utf8

	$consumerProgram = @'
using TensorSpace.Core.Data;
using TensorSpace.Core.Diagnostics;
using TensorSpace.Core.Execution;
using TensorSpace.Serialization.Json;
using TensorSpace.SignalProcessing.Analysis.Differential;
using TensorSpace.SignalProcessing.Analysis.FitQuality;
using TensorSpace.SignalProcessing.Analysis.Residual;
using TensorSpace.SignalProcessing.Analysis.Spectral;
using TensorSpace.SignalProcessing.Analysis.Statistics;
using TensorSpace.SignalProcessing.Analysis.Trends;
using TensorSpace.SignalProcessing.Analysis.TurningPoints;
using TensorSpace.SignalProcessing.Harmonic;
using TensorSpace.SignalProcessing.Smoothing;
using TensorSpace.SignalProcessing.Spectral;
using TensorSpace.SignalProcessing.Windows;
using TensorSpace.SignalProcessing.Analysis;
using System.Numerics;
using CurveFitting = TensorSpace.SignalProcessing.CurveFitting;
using TensorSpace.SignalProcessing.FourierTransforms;

const int count = 64;
const double frequency = 0.125;
double[] values = Enumerable.Range(0, count)
	.Select(index => 1.25 + (0.01 * index) + (2.0 * Math.Cos((2 * Math.PI * frequency * index) + 0.2)))
	.ToArray();
SampledSeries input = new(values, TimeAxis.CreateUniform(count, 0.5, "seconds"), "V");
NumericContext context = new();
DescriptiveStatisticsResult statistics = Require(new DescriptiveStatisticsAnalyzer().Analyze(
	input,
	new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare),
	context));
if (statistics.ObservationCount != count
	|| statistics.ValueUnit != "V"
	|| !statistics.Mean.TryGetValue(out double mean)
	|| !statistics.RootMeanSquare.TryGetValue(out double rms)
	|| !double.IsFinite(mean)
	|| !double.IsFinite(rms))
{
	throw new InvalidOperationException("T5.1 descriptive statistics package contract mismatch.");
}
Console.WriteLine($"T5.1 statistics: count={statistics.ObservationCount}; unit={statistics.ValueUnit}; mean={mean:R}; RMS={rms:R}");

LinearTrendResult globalTrend = Require(new TrendAnalyzer().AnalyzeGlobal(input, context));
RollingTrendResult rollingTrend = Require(new TrendAnalyzer().AnalyzeTrailing(input, new TrailingTrendOptions(8), context));
if (globalTrend.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.trends.global-linear"
	|| globalTrend.FitDiagnostics.ParameterCount != 2
	|| globalTrend.ValueUnit != "V"
	|| globalTrend.SampleIntervalUnit != "seconds"
	|| rollingTrend.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.trends.trailing-linear"
	|| rollingTrend.OutputCount != count - 8 + 1
	|| rollingTrend.Windows[^1].InputEndpointIndex != count - 1
	|| rollingTrend.Windows[^1].EarliestAvailabilityIndex != count - 1)
{
	throw new InvalidOperationException("T5.3 trend package contract mismatch.");
}
Console.WriteLine($"T5.3 trends: global slope/sample={globalTrend.RegressionSlopePerSample:R}; rolling windows={rollingTrend.OutputCount}; final endpoint={rollingTrend.Windows[^1].InputEndpointIndex}; center={rollingTrend.Windows[^1].EvaluationCenterSampleIndex:R}");

double[] spectralValues = Enumerable.Range(0, count)
	.Select(index => 2 * Math.Cos((2 * Math.PI * frequency * index) + 0.23))
	.ToArray();
SampledSeries spectralInput = new(spectralValues, TimeAxis.CreateUniform(count, 0.5, "seconds"), "V");
SpectrumResult existingSpectrum = Require(new SpectralEstimator().Estimate(
	spectralInput,
	WindowFunction.Create(count, WindowType.Rectangular),
	context));
double finalReturnedFrequency = existingSpectrum.Bins[^1].Frequency;
SpectrumDescription spectrumDescription = Require(new SpectrumDescriber().Describe(
	existingSpectrum,
	"V",
	new SpectrumDescriptionOptions(SpectrumMetricSelection.All,
	[
		new FrequencyBand(0, finalReturnedFrequency),
		new FrequencyBand(0.1, 0.3),
	]),
	context));
if (spectrumDescription.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.spectral.description"
	|| !spectrumDescription.TotalWindowEnergyNormalizedMeanSquare.TryGetValue(out double windowMeanSquare)
	|| !spectrumDescription.DominantFrequency.TryGetValue(out double dominantFrequency)
	|| !spectrumDescription.DominantPeriod.TryGetValue(out double dominantPeriod)
	|| !spectrumDescription.SpectralCentroid.TryGetValue(out double centroid)
	|| spectrumDescription.Bands.Length != 2
	|| !spectrumDescription.Bands[0].BandWindowEnergyNormalizedMeanSquare.TryGetValue(out _)
	|| !spectrumDescription.Bands[0].RelativeBandPower.TryGetValue(out _)
	|| dominantFrequency != 0.25
	|| dominantPeriod != 4)
{
	throw new InvalidOperationException("T5.5 spectrum description package contract mismatch.");
}
Console.WriteLine($"T5.5 spectrum: mean-square={windowMeanSquare:R} V^2; dominant={dominantFrequency:R} cycles/second; period={dominantPeriod:R} seconds; centroid={centroid:R}; bands={spectrumDescription.Bands.Length}; final-center boundary={finalReturnedFrequency:R}");

SampledSeries dcInput = new([2d, 2d, 2d, 2d], TimeAxis.CreateUniform(4, 1, "seconds"), "V");
SpectrumResult dcSpectrum = Require(new SpectralEstimator().Estimate(
	dcInput,
	WindowFunction.Create(4, WindowType.Rectangular),
	context));
SpectrumDescription dcDescription = Require(new SpectrumDescriber().Describe(
	dcSpectrum,
	"V",
	new SpectrumDescriptionOptions(SpectrumMetricSelection.SpectralCentroid),
	context));
if (!dcDescription.SpectralCentroid.TryGetValue(out double dcCentroid)
	|| BitConverter.DoubleToInt64Bits(dcCentroid) != 0)
{
	throw new InvalidOperationException("T5.5 DC-only centroid contract mismatch.");
}

SampledSeries directResiduals = new([3d, -4d, 5d], TimeAxis.CreateUniform(3, 0.5, "seconds"), "V");
ResidualDescription directResidualDescription = Require(new ResidualDescriber().Describe(
	directResiduals,
	new ResidualDescriptionOptions(
		new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare),
		includeEnergy: true),
	context));
if (!directResidualDescription.Statistics.Mean.TryGetValue(out double residualMean)
	|| !directResidualDescription.Statistics.RootMeanSquare.TryGetValue(out double directResidualRms)
	|| !directResidualDescription.Energy.TryGetValue(out double residualEnergy)
	|| residualEnergy != 50)
{
	throw new InvalidOperationException("T5.5 direct residual description package contract mismatch.");
}

HarmonicFitResult residualFit = Require(new HarmonicRegressor().Fit(
	spectralInput,
	new HarmonicFitOptions([frequency]),
	context));
ResidualDescription fitResidualDescription = Require(new ResidualDescriber().Describe(
	residualFit,
	new ResidualDescriptionOptions(
		new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.RootMeanSquare),
		includeEnergy: true),
	context));
if (!fitResidualDescription.Statistics.RootMeanSquare.TryGetValue(out double fitResidualRms)
	|| BitConverter.DoubleToInt64Bits(fitResidualRms)
		!= BitConverter.DoubleToInt64Bits(residualFit.ResidualRootMeanSquare)
	|| !fitResidualDescription.Energy.TryGetValue(out _)
	|| !fitResidualDescription.Diagnostics.IsFromHarmonicFit)
{
	throw new InvalidOperationException("T5.5 authoritative fit-RMS package contract mismatch.");
}
Console.WriteLine($"T5.5 residuals: direct mean={residualMean:R} V; RMS={directResidualRms:R} V; energy={residualEnergy:R} V^2; fit RMS reused exactly={fitResidualRms:R} V");

SampledSeries strictExtremumInput = new([0d, 3d, 0d], TimeAxis.CreateUniform(3, 0.5, "seconds"), "V");
TurningPointResult strictExtrema = Require(new LocalExtremaDetector().Detect(strictExtremumInput, context));
TurningPoint strictMaximum = strictExtrema.TurningPoints.Single();
if (strictMaximum.Kind != TurningPointKind.Maximum
	|| strictMaximum.RepresentativeIndex != 1
	|| strictMaximum.Value != 3d
	|| strictMaximum.ConfirmationIndex != 2
	|| strictMaximum.AvailabilityIndex != 2
	|| strictExtrema.Diagnostics.InputValueUnit != "V")
{
	throw new InvalidOperationException("T5.4 strict-extremum package contract mismatch.");
}

SampledSeries plateauInput = new([0d, 4d, 4d, 0d], TimeAxis.CreateUniform(4, 0.5, "seconds"), "V");
TurningPoint plateauMaximum = Require(new LocalExtremaDetector().Detect(plateauInput, context)).TurningPoints.Single();
if (plateauMaximum.Kind != TurningPointKind.Maximum
	|| plateauMaximum.RepresentativeIndex != 1
	|| plateauMaximum.PlateauStartIndex != 1
	|| plateauMaximum.PlateauEndIndex != 2
	|| plateauMaximum.ConfirmationIndex != 3
	|| plateauMaximum.AvailabilityIndex != 3)
{
	throw new InvalidOperationException("T5.4 plateau package contract mismatch.");
}

TurningPointResult noExtrema = Require(new LocalExtremaDetector().Detect(
	new SampledSeries([0d, 1d, 2d], TimeAxis.CreateUniform(3, 0.5, "seconds"), "V"),
	context));
if (!noExtrema.TurningPoints.IsEmpty || noExtrema.Diagnostics.EventCount != 0)
{
	throw new InvalidOperationException("T5.4 empty-success package contract mismatch.");
}
Console.WriteLine($"T5.4 extrema: strict maximum at {strictMaximum.RepresentativeIndex}, available={strictMaximum.AvailabilityIndex}; plateau=[{plateauMaximum.PlateauStartIndex},{plateauMaximum.PlateauEndIndex}], representative={plateauMaximum.RepresentativeIndex}; monotone result empty-success");

FirstDifferenceResult rawDifference = Require(new BackwardDifferenceAnalyzer().FirstDifference(input, context));
FirstDividedDifferenceResult dividedDifference = Require(new BackwardDifferenceAnalyzer().FirstDividedDifference(input, context));
SecondDifferenceResult secondDifference = Require(new BackwardDifferenceAnalyzer().SecondDifference(input, context));
SecondDividedDifferenceResult secondDividedDifference = Require(new BackwardDifferenceAnalyzer().SecondDividedDifference(input, context));
if (rawDifference.Series.Count != count - 1
	|| dividedDifference.Series.Count != count - 1
	|| secondDifference.Series.Count != count - 2
	|| secondDividedDifference.Series.Count != count - 2
	|| rawDifference.Diagnostics.OutputToInputIndexOffset != 1
	|| rawDifference.Diagnostics.EvaluationCoordinateOffset != 0.5
	|| rawDifference.Diagnostics.AvailabilityCoordinateOffset != 1
	|| dividedDifference.Diagnostics.OutputToInputIndexOffset != 1
	|| dividedDifference.Diagnostics.EvaluationCoordinateOffset != 0.5
	|| dividedDifference.Diagnostics.AvailabilityCoordinateOffset != 1
	|| secondDifference.Diagnostics.OutputToInputIndexOffset != 2
	|| secondDifference.Diagnostics.EvaluationCoordinateOffset != 1
	|| secondDifference.Diagnostics.AvailabilityCoordinateOffset != 2
	|| secondDividedDifference.Diagnostics.OutputToInputIndexOffset != 2
	|| secondDividedDifference.Diagnostics.EvaluationCoordinateOffset != 1
	|| secondDividedDifference.Diagnostics.AvailabilityCoordinateOffset != 2
	|| rawDifference.Diagnostics.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.differential.backward-first-difference"
	|| dividedDifference.Diagnostics.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.differential.backward-first-divided-difference"
	|| secondDifference.Diagnostics.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.differential.backward-second-difference"
	|| secondDividedDifference.Diagnostics.AlgorithmDescriptor.Id != "tensorspace.signal.analysis.differential.backward-second-divided-difference"
	|| rawDifference.Series.ValueUnit != "V"
	|| dividedDifference.Series.ValueUnit != "V/seconds"
	|| secondDifference.Series.ValueUnit != "V"
	|| secondDividedDifference.Series.ValueUnit != "V/(seconds)^2")
{
	throw new InvalidOperationException("T5.2 differential package contract mismatch.");
}
Console.WriteLine($"T5.2 differences: first raw/divided={rawDifference.Series.Count}/{dividedDifference.Series.Count}; second raw/divided={secondDifference.Series.Count}/{secondDividedDifference.Series.Count}; units first raw={rawDifference.Series.ValueUnit}, first divided={dividedDifference.Series.ValueUnit}, second raw={secondDifference.Series.ValueUnit}, second divided={secondDividedDifference.Series.ValueUnit}; first endpoint=j+{rawDifference.Diagnostics.OutputToInputIndexOffset}, evaluation=j+{rawDifference.Diagnostics.EvaluationCoordinateOffset:R}, available=j+{rawDifference.Diagnostics.AvailabilityCoordinateOffset:R}; second endpoint=j+{secondDifference.Diagnostics.OutputToInputIndexOffset}, evaluation=j+{secondDifference.Diagnostics.EvaluationCoordinateOffset:R}, available=j+{secondDifference.Diagnostics.AvailabilityCoordinateOffset:R}");

SmoothingResult identity = Require(new IdentitySmoother().Smooth(input, context));
if (identity.SmoothedSeries.Count != count || identity.Diagnostics.OutputToInputIndexOffset != 0)
{
	throw new InvalidOperationException("Identity result contract mismatch.");
}

foreach (int windowSize in new[] { 2, 3, 5 })
{
	SmoothingResult smoothed = Require(new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(windowSize)).Smooth(input, context));
	int expectedCount = count - windowSize + 1;
	if (smoothed.SmoothedSeries.Count != expectedCount
		|| smoothed.Diagnostics.OutputToInputIndexOffset != windowSize - 1
		|| smoothed.SmoothedSeries.Axis.SampleInterval != 0.5
		|| smoothed.SmoothedSeries.Axis.SampleIntervalUnit != "seconds")
	{
		throw new InvalidOperationException($"SMA-{windowSize} shape or mapping mismatch.");
	}

	SpectrumResult spectrum = Require(new SpectralEstimator().Estimate(
		smoothed.SmoothedSeries,
		WindowFunction.Create(expectedCount, WindowType.Rectangular),
		context));
	if (spectrum.SampleCount != expectedCount)
	{
		throw new InvalidOperationException("FFT did not consume the transformed record length.");
	}

	HarmonicFitResult fit = Require(new HarmonicRegressor().Fit(
		smoothed.SmoothedSeries,
		new HarmonicFitOptions([frequency], includeLinearTrend: true),
		context));
	HarmonicModelSnapshot snapshot = fit.ToModelSnapshot();
	NumericResult<string> json = HarmonicModelJson.Serialize(snapshot);
	string serialized = Require(json);
	HarmonicModelSnapshot restored = Require(HarmonicModelJson.Deserialize(serialized));
	double localIndex = restored.Parameters.CenterSampleIndex;
	double before = Require(new HarmonicModelEvaluator().Evaluate(snapshot, localIndex, context));
	double after = Require(new HarmonicModelEvaluator().Evaluate(restored, localIndex, context));
	if (before != after || restored.Parameters.TrainingSampleCount != expectedCount)
	{
		throw new InvalidOperationException("Model evaluation changed after JSON restoration.");
	}

	double originalIndex = localIndex + smoothed.Diagnostics.OutputToInputIndexOffset;
	double mappedLocalIndex = originalIndex - smoothed.Diagnostics.OutputToInputIndexOffset;
	if (mappedLocalIndex != localIndex)
	{
		throw new InvalidOperationException("Original/local coordinate mapping failed.");
	}
	Console.WriteLine($"SMA-{windowSize}: outputs={expectedCount}; FFT bins={spectrum.Bins.Length}; model center local={localIndex:R}; mapped original={originalIndex:R}; JSON restore evaluation={after:R}");
}

NumericResult<SmoothingResult> invalid = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(count + 1))
	.Smooth(input, context);
if (invalid.IsSuccess || invalid.ErrorCode != SmoothingErrorCodes.WindowExceedsInput)
{
	throw new InvalidOperationException("Expected the stable window-exceeds-input failure.");
}
Console.WriteLine($"Expected numerical failure preserved: {invalid.ErrorCode}");
// T6.1 general-purpose complex Fourier transform, reached through package references only.
Complex[] fourierSignal = [Complex.One, new Complex(2d, 0d), new Complex(3d, 0d), new Complex(4d, 0d)];
FourierTransform fourier = new();
if (FourierBackendProvenance.ProviderName != "ManagedFourierTransformProvider"
	|| FourierBackendProvenance.ProviderSource != "private-instance"
	|| FourierBackendProvenance.DependencyVersion != "MathNet.Numerics 5.0.0"
	|| FourierBackendProvenance.ScalingRequested != "NoScaling")
{
	throw new InvalidOperationException("T6.1 Fourier package provenance constants mismatch.");
}
FourierTransformResult coefficients = Require(fourier.Forward(fourierSignal, FourierNormalization.Backward, context));
if (coefficients.Length != 4
	|| coefficients.Direction != FourierDirection.Forward
	|| coefficients.Normalization != FourierNormalization.Backward
	|| coefficients.ScaleFactor != 1d
	|| coefficients.BackendPath != FourierBackendPath.Radix2
	|| coefficients.InternalTransformLength != 4
	|| coefficients.Backend.BackendPath != FourierBackendPath.Radix2
	|| coefficients.Backend.InternalTransformLength != 4
	|| coefficients.Algorithm.Id != "fourier.forward")
{
	throw new InvalidOperationException("T6.1 Fourier forward provenance or normalization mismatch.");
}
Complex firstNonDcCoefficient = coefficients.Coefficient[1];
if (Math.Abs(firstNonDcCoefficient.Real + 2d) > 1e-12 || Math.Abs(firstNonDcCoefficient.Imaginary - 2d) > 1e-12)
{
	throw new InvalidOperationException("T6.1 Fourier independently known coefficient mismatch.");
}
Console.WriteLine($"T6.1 Fourier forward: N={coefficients.Length}; provider={FourierBackendProvenance.ProviderName} ({FourierBackendProvenance.ProviderSource}); path={coefficients.BackendPath}; internal={coefficients.InternalTransformLength}; scale={coefficients.ScaleFactor}; X[1]={firstNonDcCoefficient.Real}+{firstNonDcCoefficient.Imaginary}i");
double[] originalValues = [1d, 2d, 3d, 4d];
FourierTransformResult reconstructed = Require(fourier.Inverse(coefficients.Coefficient.ToArray(), FourierNormalization.Backward, context));
double maximumReconstructionError = 0d;
for (int index = 0; index < 4; index = index + 1)
{
	double realError = reconstructed.Coefficient[index].Real - originalValues[index];
	double imaginaryError = reconstructed.Coefficient[index].Imaginary;
	maximumReconstructionError = Math.Max(maximumReconstructionError, Math.Sqrt((realError * realError) + (imaginaryError * imaginaryError)));
}
if (maximumReconstructionError > 1e-12 || reconstructed.ScaleFactor != 0.25 || reconstructed.BackendPath != FourierBackendPath.Radix2 || reconstructed.InternalTransformLength != 4)
{
	throw new InvalidOperationException("T6.1 Fourier inverse reconstruction mismatch.");
}
Console.WriteLine($"T6.1 Fourier inverse: scale={reconstructed.ScaleFactor}; max complex reconstruction error={maximumReconstructionError:E}; provider={FourierBackendProvenance.ProviderName}");

// T6.3 real-input forward transform and real reconstruction, reached through package references only.
FourierTransformResult realForward = Require(fourier.ForwardReal(originalValues, FourierNormalization.Backward, context));
if (realForward.Length != 4
	|| realForward.Direction != FourierDirection.Forward
	|| realForward.Normalization != FourierNormalization.Backward
	|| realForward.Algorithm.Id != "fourier.real-forward"
	|| realForward.ScaleFactor != 1d
	|| realForward.BackendPath != FourierBackendPath.Radix2
	|| realForward.InternalTransformLength != 4)
{
	throw new InvalidOperationException("T6.3 real-input forward provenance or normalization mismatch.");
}
for (int index = 0; index < 4; index = index + 1)
{
	if (realForward.Coefficient[index].Real != coefficients.Coefficient[index].Real
		|| realForward.Coefficient[index].Imaginary != coefficients.Coefficient[index].Imaginary)
	{
		throw new InvalidOperationException("T6.3 real-input forward differs from the complex forward of the same signal.");
	}
}
FourierRealReconstructor realReconstructor = new();
FourierRealReconstructionResult realReconstruction = Require(realReconstructor.Reconstruct(realForward.Coefficient.AsSpan(), FourierNormalization.Backward, context));
if (realReconstruction.Length != 4
	|| realReconstruction.Direction != FourierDirection.Inverse
	|| realReconstruction.Normalization != FourierNormalization.Backward
	|| realReconstruction.Algorithm.Id != "fourier.real-reconstruct"
	|| realReconstruction.ScaleFactor != 0.25
	|| realReconstruction.Value.Length != 4
	|| realReconstruction.MaxSymmetryResidual > 1e-12
	|| realReconstruction.MaxOutputImaginaryResidual > 1e-12)
{
	throw new InvalidOperationException("T6.3 real reconstruction metadata mismatch.");
}
double maximumRealReconstructionError = 0d;
for (int index = 0; index < 4; index = index + 1)
{
	if (realReconstruction.Value[index] != reconstructed.Coefficient[index].Real)
	{
		throw new InvalidOperationException("T6.3 real reconstruction differs from the published real part of the complex inverse.");
	}

	maximumRealReconstructionError = Math.Max(maximumRealReconstructionError, Math.Abs(realReconstruction.Value[index] - originalValues[index]));
}
if (maximumRealReconstructionError > 1e-12)
{
	throw new InvalidOperationException("T6.3 real reconstruction does not restore the original real signal.");
}
Console.WriteLine($"T6.3 real forward: N={realForward.Length}; algorithm={realForward.Algorithm.Id}; scale={realForward.ScaleFactor}; T6.3 real reconstruction: max symmetry residual={realReconstruction.MaxSymmetryResidual:E}; max imaginary residual={realReconstruction.MaxOutputImaginaryResidual:E}; max real restoration error={maximumRealReconstructionError:E}");

// T6.2 general-purpose frequency coordinates and coefficient permutations, reached through package references only.
FourierFrequencyUtility frequencyUtility = new();
FourierBinCoordinate nyquistBin = frequencyUtility.Resolve(4, 8);
if (nyquistBin.Index != 4
	|| nyquistBin.SignedIndex != -4
	|| nyquistBin.CyclesPerSample != -0.5d
	|| !nyquistBin.IsNyquist
	|| nyquistBin.IsDc
	|| nyquistBin.ConjugatePartnerIndex != 4
	|| frequencyUtility.SignedIndex(1, 8) != 1
	|| frequencyUtility.SignedIndex(7, 8) != -1
	|| frequencyUtility.SignedIndex(3, 7) != 3
	|| frequencyUtility.SignedIndex(4, 7) != -3
	|| frequencyUtility.IsNyquistIndex(3, 7)
	|| frequencyUtility.ConjugatePartnerIndex(3, 8) != 5
	|| frequencyUtility.ConjugatePartnerIndex(5, 8) != 3
	|| frequencyUtility.ConjugatePartnerIndex(frequencyUtility.ConjugatePartnerIndex(3, 8), 8) != 3
	|| !frequencyUtility.IsDcIndex(0, 8)
	|| frequencyUtility.IsDcIndex(1, 8))
{
	throw new InvalidOperationException("T6.2 signed bin-coordinate package contract mismatch.");
}
Console.WriteLine($"T6.2 bin coordinate: N=8 k=4 signed={nyquistBin.SignedIndex}; cycles={nyquistBin.CyclesPerSample}; partner={nyquistBin.ConjugatePartnerIndex}; Nyquist=true");
FourierFrequencyAxis axis = Require(frequencyUtility.ResolveFrequencyAxis(8, 0.5d, "seconds", context));
int[] expectedSignedIndex = [0, 1, 2, 3, -4, -3, -2, -1];
double[] expectedFrequency = [0d, 0.25d, 0.5d, 0.75d, -1d, -0.75d, -0.5d, -0.25d];
if (axis.Length != 8
	|| axis.SampleInterval != 0.5d
	|| axis.SampleIntervalUnit != "seconds"
	|| axis.FrequencyUnit != "cycles per seconds"
	|| axis.FrequencyResolution != 0.25d
	|| axis.SignedCyclesPerSample[4] != -0.5d)
{
	throw new InvalidOperationException("T6.2 physical frequency-axis metadata mismatch.");
}
for (int bin = 0; bin < 8; bin = bin + 1)
{
	if (axis.SignedIndex[bin] != expectedSignedIndex[bin] || axis.Frequency[bin] != expectedFrequency[bin])
	{
		throw new InvalidOperationException("T6.2 physical frequency-axis coordinate mismatch.");
	}
}
Console.WriteLine($"T6.2 frequency axis: N={axis.Length}; resolution={axis.FrequencyResolution}; unit={axis.FrequencyUnit}; F[4]={axis.Frequency[4]}");
FourierShift shift = new();
Complex[] tagged = [Complex.One, new Complex(2d, 0d), new Complex(3d, 0d), new Complex(4d, 0d), new Complex(5d, 0d), new Complex(6d, 0d), new Complex(7d, 0d), new Complex(8d, 0d)];
FourierShiftResult shifted = Require(shift.Shift(tagged, context));
int[] expectedShiftOrder = [4, 5, 6, 7, 0, 1, 2, 3];
if (shifted.Length != 8 || shifted.ShiftAmount != 4 || shifted.Direction != FourierShiftDirection.Shift)
{
	throw new InvalidOperationException("T6.2 FFT-shift metadata mismatch.");
}
for (int position = 0; position < 8; position = position + 1)
{
	int sourceIndex = expectedShiftOrder[position];
	if (shifted.Coefficient[position].Real != tagged[sourceIndex].Real || shifted.Coefficient[position].Imaginary != tagged[sourceIndex].Imaginary)
	{
		throw new InvalidOperationException("T6.2 FFT-shift permutation mismatch.");
	}
	if (frequencyUtility.ShiftedPositionOfOriginalIndex(sourceIndex, 8) != position || frequencyUtility.OriginalIndexAtShiftedPosition(position, 8) != sourceIndex)
	{
		throw new InvalidOperationException("T6.2 shift coordinate helpers disagree with the published permutation.");
	}
}
// F44: the inverse shift consumes the published immutable coefficients through AsSpan(), with no
// caller-side full-array copy, and restores the original input bitwise.
FourierShiftResult restoredShift = Require(shift.InverseShift(shifted.Coefficient.AsSpan(), context));
if (restoredShift.Length != 8 || restoredShift.ShiftAmount != 4 || restoredShift.Direction != FourierShiftDirection.InverseShift)
{
	throw new InvalidOperationException("T6.2 inverse-shift metadata mismatch.");
}
for (int original = 0; original < 8; original = original + 1)
{
	if (System.BitConverter.DoubleToInt64Bits(restoredShift.Coefficient[original].Real) != System.BitConverter.DoubleToInt64Bits(tagged[original].Real)
		|| System.BitConverter.DoubleToInt64Bits(restoredShift.Coefficient[original].Imaginary) != System.BitConverter.DoubleToInt64Bits(tagged[original].Imaginary))
	{
		throw new InvalidOperationException("T6.2 inverse-shift bitwise restoration mismatch.");
	}
}

// Direct T6.1 -> T6.2 composition: the forward coefficients are permuted straight out of the
// immutable FourierTransformResult, then restored, with no intermediate array built by the caller.
FourierShiftResult shiftedFourier = Require(shift.Shift(coefficients.Coefficient.AsSpan(), context));
FourierShiftResult restoredFourier = Require(shift.InverseShift(shiftedFourier.Coefficient.AsSpan(), context));
if (shiftedFourier.Length != 4 || shiftedFourier.ShiftAmount != 2 || restoredFourier.ShiftAmount != 2)
{
	throw new InvalidOperationException("T6.2 composed shift metadata mismatch.");
}
int[] expectedFourierOrder = [2, 3, 0, 1];
for (int position = 0; position < 4; position = position + 1)
{
	Complex moved = shiftedFourier.Coefficient[position];
	Complex source = coefficients.Coefficient[expectedFourierOrder[position]];
	if (System.BitConverter.DoubleToInt64Bits(moved.Real) != System.BitConverter.DoubleToInt64Bits(source.Real)
		|| System.BitConverter.DoubleToInt64Bits(moved.Imaginary) != System.BitConverter.DoubleToInt64Bits(source.Imaginary))
	{
		throw new InvalidOperationException("T6.2 composed shift of T6.1 coefficients mismatch.");
	}
	if (System.BitConverter.DoubleToInt64Bits(restoredFourier.Coefficient[position].Real) != System.BitConverter.DoubleToInt64Bits(coefficients.Coefficient[position].Real)
		|| System.BitConverter.DoubleToInt64Bits(restoredFourier.Coefficient[position].Imaginary) != System.BitConverter.DoubleToInt64Bits(coefficients.Coefficient[position].Imaginary))
	{
		throw new InvalidOperationException("T6.2 composed inverse-shift restoration mismatch.");
	}
}
Console.WriteLine($"T6.2 shift: amount={shifted.ShiftAmount}; direction={shifted.Direction}; order={string.Join(",", expectedShiftOrder)}; inverse-shift restoration bitwise-identical; T6.1 coefficients composed via AsSpan with amount={shiftedFourier.ShiftAmount}");

// T2.6.1 extended harmonic solver diagnostics, reached through package references only.
HarmonicFitOptions extendedOptions = new(
	[0.25d],
	includeLinearTrend: false,
	illConditioningPolicy: IllConditioningPolicy.Reject,
	singularValueRetention: HarmonicSingularValueRetention.FullArray);
if (extendedOptions.SingularValueRetention != HarmonicSingularValueRetention.FullArray
	|| extendedOptions.IncludeLinearTrend
	|| extendedOptions.FrequenciesCyclesPerSample.Length != 1)
{
	throw new InvalidOperationException("T2.6.1 retention selection mismatch.");
}
double[] extendedObservations = new double[64];
for (int sample = 0; sample < 64; sample = sample + 1)
{
	extendedObservations[sample] = Math.Cos(2d * Math.PI * 0.25d * sample);
}
SampledSeries extendedInput = new(extendedObservations, TimeAxis.CreateUniform(64, 0.5, "seconds"), "V");
NumericContext extendedContext = new(budget: new NumericBudget(1_000_000, 16, TimeSpan.FromSeconds(30)));
HarmonicRegressor extendedRegressor = new();
HarmonicFitAttempt extendedAttempt = extendedRegressor.Attempt(extendedInput, extendedOptions, extendedContext);
if (extendedAttempt.Outcome != HarmonicFitOutcome.Succeeded
	|| !extendedAttempt.Fit.IsSuccess
	|| extendedAttempt.FailureStage is not null
	|| extendedAttempt.Diagnostics is not null
	|| extendedAttempt.Warnings.Length != 0)
{
	throw new InvalidOperationException("T2.6.1 successful fit attempt mismatch.");
}
HarmonicFitResult extendedFit = extendedAttempt.Fit.Value;
HarmonicSolverDiagnostics? carrier = extendedFit.SolverDiagnostics;
if (carrier is null
	|| carrier.Retention != HarmonicSingularValueRetention.FullArray
	|| carrier.DesignConvention != HarmonicDesignConvention.ColumnNormalized
	|| carrier.SampleCount != 64
	|| carrier.ParameterCount != 3
	|| carrier.SingularValues.Length != 3
	|| !double.IsFinite(carrier.MaximumSingularValue)
	|| !double.IsFinite(carrier.MinimumSingularValue))
{
	throw new InvalidOperationException("T2.6.1 FullArray carrier invariants mismatch.");
}
double retainedMaximum = carrier.SingularValues[0];
double retainedMinimum = carrier.SingularValues[0];
for (int index = 0; index < carrier.SingularValues.Length; index = index + 1)
{
	// The published extrema must agree with the same-operation retained array, independent of provider order.
	retainedMaximum = Math.Max(retainedMaximum, carrier.SingularValues[index]);
	retainedMinimum = Math.Min(retainedMinimum, carrier.SingularValues[index]);
}
if (retainedMaximum != carrier.MaximumSingularValue
	|| retainedMinimum != carrier.MinimumSingularValue
	|| extendedFit.Diagnostics.NumericalRank != 3)
{
	throw new InvalidOperationException("T2.6.1 retained extrema disagree with the retained array.");
}
Console.WriteLine($"T2.6.1 attempt: outcome={extendedAttempt.Outcome}; retention={carrier.Retention}; convention={carrier.DesignConvention}; sigma=[{string.Join(",", carrier.SingularValues)}]; max={carrier.MaximumSingularValue:R}; min={carrier.MinimumSingularValue:R}");
HarmonicFitAttempt rejectedAttempt = extendedRegressor.Attempt(
	extendedInput,
	new HarmonicFitOptions(
		[0.25d, Math.BitIncrement(0.25d)],
		includeLinearTrend: false,
		illConditioningPolicy: IllConditioningPolicy.Reject,
		singularValueRetention: HarmonicSingularValueRetention.FullArray),
	extendedContext);
if (rejectedAttempt.Outcome != HarmonicFitOutcome.Rejected
	|| rejectedAttempt.Fit.IsSuccess
	|| rejectedAttempt.FailureCode != HarmonicFitErrorCodes.RankDeficient
	|| rejectedAttempt.FailureStage != HarmonicFitFailureStage.RankRejection)
{
	throw new InvalidOperationException("T2.6.1 rejected attempt classification mismatch.");
}
HarmonicFitFailureDiagnostics? rejectedDiagnostics = rejectedAttempt.Diagnostics;
if (rejectedDiagnostics is null
	|| rejectedDiagnostics.SingularValues.Length != 5
	|| rejectedDiagnostics.NumericalRank >= 5
	|| rejectedDiagnostics.ConditionNumberAvailable
	|| rejectedDiagnostics.ConditionNumber != 0d
	|| !(rejectedDiagnostics.RankTolerance > 0d)
	|| !double.IsFinite(rejectedDiagnostics.RankTolerance))
{
	throw new InvalidOperationException("T2.6.1 rejected attempt diagnostics mismatch.");
}
Console.WriteLine($"T2.6.1 rejected attempt: stage={rejectedAttempt.FailureStage}; code={rejectedAttempt.FailureCode}; rank={rejectedDiagnostics.NumericalRank}; rankTolerance={rejectedDiagnostics.RankTolerance:E}; condition available={rejectedDiagnostics.ConditionNumberAvailable}");
NumericResult<HarmonicFitResult> extendedLegacy = extendedRegressor.Fit(extendedInput, extendedOptions, extendedContext);
if (!extendedLegacy.IsSuccess)
{
	throw new InvalidOperationException($"T2.6.1 legacy Fit API failed: {extendedLegacy.ErrorCode}: {extendedLegacy.ErrorMessage}");
}
HarmonicFitResult extendedLegacyResult = extendedLegacy.Value;
if (BitConverter.DoubleToInt64Bits(extendedLegacyResult.ResidualRootMeanSquare)
		!= BitConverter.DoubleToInt64Bits(extendedFit.ResidualRootMeanSquare)
	|| extendedLegacyResult.Diagnostics.NumericalRank != extendedFit.Diagnostics.NumericalRank
	|| BitConverter.DoubleToInt64Bits(extendedLegacyResult.Diagnostics.ConditionNumber)
		!= BitConverter.DoubleToInt64Bits(extendedFit.Diagnostics.ConditionNumber))
{
	throw new InvalidOperationException("T2.6.1 Fit and Attempt numerical equivalence mismatch.");
}
string extendedAttemptJson = Require(HarmonicModelJson.Serialize(extendedFit.ToModelSnapshot()));
string extendedFitJson = Require(HarmonicModelJson.Serialize(extendedLegacyResult.ToModelSnapshot()));
if (extendedAttemptJson != extendedFitJson)
{
	throw new InvalidOperationException("T2.6.1 portable snapshot JSON differs between Fit and Attempt.");
}
Console.WriteLine($"T2.6.1 Fit/Attempt equivalence: identical portable snapshot JSON ({extendedAttemptJson.Length} characters); diagnostics remain in-memory only");

// T2.6.2 goodness of fit and source verification, reached through package references only.
SampledSeries qualitySource = new(
	new double[] { 1d, 1d, 2d, 1.5d, 3d },
	TimeAxis.CreateUniform(5, 1d, "sample"),
	"unit");
HarmonicFitOptions qualityOptions26 = new(
	[0.25d],
	includeLinearTrend: true,
	illConditioningPolicy: IllConditioningPolicy.Reject,
	singularValueRetention: HarmonicSingularValueRetention.Extrema,
	retainSourceSeries: true);
if (!qualityOptions26.RetainSourceSeries)
{
	throw new InvalidOperationException("T2.6.2 source-retention selection mismatch.");
}
NumericResult<HarmonicFitResult> qualityFitResult = extendedRegressor.Fit(qualitySource, qualityOptions26, extendedContext);
if (!qualityFitResult.IsSuccess)
{
	throw new InvalidOperationException($"T2.6.2 retaining fit failed: {qualityFitResult.ErrorCode}: {qualityFitResult.ErrorMessage}");
}
HarmonicFitResult qualityFit = qualityFitResult.Value;
if (qualityFit.SourceSeries is null || qualityFit.SourceSeries != qualitySource)
{
	throw new InvalidOperationException("T2.6.2 retained source is not the consumed instance.");
}
HarmonicSolverDiagnostics? qualitySolver = qualityFit.SolverDiagnostics;
if (qualitySolver is null
	|| qualitySolver.Retention != HarmonicSingularValueRetention.Extrema
	|| qualitySolver.SingularValues.Length != 0
	|| !double.IsFinite(qualitySolver.MaximumSingularValue)
	|| !double.IsFinite(qualitySolver.MinimumSingularValue))
{
	throw new InvalidOperationException("T2.6.2 solver-diagnostics API regression.");
}
FitQualityOptions identitySelection = new(FitQualitySelection.All, SourceVerificationMode.ReferenceIdentity);
NumericResult<FitQualityResult> quality = new FitQualityAnalyzer().Analyze(qualitySource, qualityFit, identitySelection, extendedContext);
if (!quality.IsSuccess)
{
	throw new InvalidOperationException($"T2.6.2 identity-verified goodness-of-fit analysis failed: {quality.ErrorCode}: {quality.ErrorMessage}");
}
FitQualityResult verified = quality.Value;
if (verified.SourceVerification != SourceVerificationVerdict.VerifiedByReferenceIdentity
	|| verified.TotalSumOfSquares.State != AnalysisMetricState.Available
	|| verified.CoefficientOfDetermination.State != AnalysisMetricState.Available
	|| verified.TotalSumOfSquaresUnit != "unit^2"
	|| verified.ObservationCount != 5
	|| verified.WorkEstimateVersion != 1
	|| verified.MemoryEstimateVersion != 1)
{
	throw new InvalidOperationException("T2.6.2 verified goodness-of-fit carrier mismatch.");
}
SampledSeries lookalike = new(
	new double[] { 1d, 1d, 2d, 1.5d, 3d },
	TimeAxis.CreateUniform(5, 1d, "sample"),
	"unit");
NumericResult<FitQualityResult> mismatch = new FitQualityAnalyzer().Analyze(lookalike, qualityFit, identitySelection, extendedContext);
if (mismatch.IsSuccess
	|| mismatch.ErrorCode != AnalysisErrorCodes.SourceSeriesMismatch)
{
	throw new InvalidOperationException("T2.6.2 equal-content distinct source was not rejected under reference identity.");
}
FitQualityOptions predicateSelection = new(FitQualitySelection.All, SourceVerificationMode.ConsistencyPredicate);
NumericResult<FitQualityResult> consistent = new FitQualityAnalyzer().Analyze(lookalike, qualityFit, predicateSelection, extendedContext);
if (!consistent.IsSuccess
	|| consistent.Value.SourceVerification != SourceVerificationVerdict.ConsistentNotVerified
	|| !consistent.Warnings.Any(warning => warning.Code == AnalysisWarningCodes.SourceIdentityUnverified))
{
	throw new InvalidOperationException("T2.6.2 residual-consistency tier must report ConsistentNotVerified with the unverified-identity warning.");
}
ResidualDescriptionOptions qualityResidualOptions = new(
	new DescriptiveStatisticsOptions(
		DescriptiveStatisticSelection.Mean | DescriptiveStatisticSelection.MeanAbsoluteValue),
	includeEnergy: true);
NumericResult<ResidualDescription> qualityResidual = new ResidualDescriber().Describe(qualityFit, qualityResidualOptions, extendedContext);
if (!qualityResidual.IsSuccess
	|| qualityResidual.Value.Energy.State != AnalysisMetricState.Available
	|| qualityResidual.Value.Statistics.MeanAbsoluteValue.State != AnalysisMetricState.Available)
{
	throw new InvalidOperationException($"T2.6.2 residual energy and mean absolute value unavailable: {qualityResidual.ErrorCode}: {qualityResidual.ErrorMessage}");
}
Console.WriteLine($"T2.6.2 goodness of fit: source identity verified by reference; SSE={qualityResidual.Value.Energy.Value}; SST={verified.TotalSumOfSquares.Value}; R-squared={verified.CoefficientOfDetermination.Value}; MAE={qualityResidual.Value.Statistics.MeanAbsoluteValue.Value}; equal-content distinct source rejected with {mismatch.ErrorCode}");

// T2.6.3 optional transformation composition, reached through package references only.
double[] compositionValues = Enumerable.Range(0, 16)
	.Select(index => 0.75d + (2.5d * Math.Cos((2d * Math.PI * 0.0625d * (index - 7.5d)) + 0.4d)))
	.ToArray();
SampledSeries compositionSource = new(compositionValues, TimeAxis.CreateUniform(16, 1d, "sample"), "unit");
NumericResult<SmoothingResult> compositionIdentity = new IdentitySmoother().Smooth(compositionSource, extendedContext);
if (!compositionIdentity.IsSuccess || compositionIdentity.Value.SmoothedSeries.Count != 16)
{
	throw new InvalidOperationException("T2.6.3 identity transformation mismatch.");
}
SampledSeries compositionIdentityOutput = Require(compositionIdentity).SmoothedSeries;
if (compositionIdentityOutput.Count != 16 || compositionIdentityOutput.Axis.SampleIntervalUnit != "sample")
{
	throw new InvalidOperationException("T2.6.3 identity transformation mismatch.");
}
for (int identityIndex = 0; identityIndex < 16; identityIndex++)
{
	if (compositionIdentityOutput.Values[identityIndex] != compositionSource.Values[identityIndex])
	{
		throw new InvalidOperationException("T2.6.3 identity transformation is not value-preserving.");
	}
}
// The trailing window consumes the identity stage's own output, so the chain is an
// actual composition rather than two independent branches of one input.
NumericResult<SmoothingResult> compositionSmoothed = new SimpleMovingAverageSmoother(new SimpleMovingAverageOptions(3)).Smooth(compositionIdentityOutput, extendedContext);
SampledSeries transformed = Require(compositionSmoothed).SmoothedSeries;
if (transformed.Count != 14 || transformed.ValueUnit != "unit")
{
	throw new InvalidOperationException("T2.6.3 trailing-window alignment mismatch.");
}
HarmonicFitOptions compositionOptions = new(
	[0.0625d],
	includeLinearTrend: false,
	illConditioningPolicy: IllConditioningPolicy.Reject,
	singularValueRetention: HarmonicSingularValueRetention.FullArray,
	retainSourceSeries: true);
HarmonicFitResult composed = Require(extendedRegressor.Fit(transformed, compositionOptions, extendedContext));
if (composed.SourceSeries != transformed || composed.Diagnostics.SampleCount != 14)
{
	throw new InvalidOperationException("T2.6.3 transformed-series source identity mismatch.");
}
FitQualityOptions compositionSelection = new(FitQualitySelection.All, SourceVerificationMode.ReferenceIdentity);
FitQualityResult compositionQuality = Require(new FitQualityAnalyzer().Analyze(transformed, composed, compositionSelection, extendedContext));
if (compositionQuality.SourceVerification != SourceVerificationVerdict.VerifiedByReferenceIdentity)
{
	throw new InvalidOperationException("T2.6.3 transformed-series identity verification mismatch.");
}
ResidualDescription compositionDescription = Require(new ResidualDescriber().Describe(
	composed,
	new ResidualDescriptionOptions(
		new DescriptiveStatisticsOptions(DescriptiveStatisticSelection.All | DescriptiveStatisticSelection.MeanAbsoluteValue),
		includeEnergy: true),
	extendedContext));
HarmonicModelSnapshot compositionModel = composed.ToModelSnapshot();
double compositionEvaluation = Require(new HarmonicModelEvaluator().Evaluate(compositionModel, 6.5d, extendedContext));
Console.WriteLine($"T2.6.3 composition: identity -> trailing SMA(3) -> harmonic fit -> goodness of fit -> residual description; transformed count={transformed.Count}; source identity verified for the transformed series; SST={compositionQuality.TotalSumOfSquares.Value}; R-squared={compositionQuality.CoefficientOfDetermination.Value}; SSE={compositionDescription.Energy.Value}; RMS={compositionDescription.Statistics.RootMeanSquare.Value}; MAE={compositionDescription.Statistics.MeanAbsoluteValue.Value}; portable evaluation at 6.5={compositionEvaluation:R}");

// T7.4: the goodness-of-fit diagnostics surface on the curve-fitting subsystem, exercised through the
// published package only. A narrower-than-All residual pair, the identity tier, and the predicate tier
// are each requested explicitly against a source-retaining fit. The curve-fitting namespace is aliased
// because IllConditioningPolicy is published by both the curve-fitting and harmonic subsystems.
CurveFitting.ObservationSet qualityObservations = new([0d, 1d, 2d, 3d, 4d], [1.5d, 1.5d, 2.5d, 4.5d, 5d], "sample", "unit");
CurveFitting.CurveFitResult curveFit = Require(new CurveFitting.CurveRegressor().Fit(qualityObservations, new CurveFitting.CurveFitOptions(degree: 1, retainSource: true), extendedContext));
if (curveFit.Source != qualityObservations)
{
	throw new InvalidOperationException("T7.4 fit did not retain the consumed observation set.");
}
CurveFitting.CurveFitQualityOptions residualPair = new(CurveFitting.CurveFitQualitySelection.SumOfResidualSquares | CurveFitting.CurveFitQualitySelection.MeanAbsoluteError, CurveFitting.CurveSourceVerificationMode.NotRequested);
CurveFitting.CurveFitQualityResult pairQuality = Require(new CurveFitting.CurveFitQualityAnalyzer().Analyze(curveFit, curveFit.Source!, residualPair, extendedContext));
if (pairQuality.SourceVerification != CurveFitting.CurveSourceVerificationVerdict.NotRequested
	|| pairQuality.TotalSumOfSquares.State != AnalysisMetricState.NotRequested
	|| pairQuality.CoefficientOfDetermination.State != AnalysisMetricState.NotRequested)
{
	throw new InvalidOperationException("T7.4 residual-only selection did not publish the declared metric states.");
}
CurveFitting.CurveFitQualityOptions curveIdentitySelection = new(CurveFitting.CurveFitQualitySelection.All, CurveFitting.CurveSourceVerificationMode.ReferenceIdentity);
CurveFitting.CurveFitQualityResult identityQuality = Require(new CurveFitting.CurveFitQualityAnalyzer().Analyze(curveFit, curveFit.Source!, curveIdentitySelection, extendedContext));
if (identityQuality.SourceVerification != CurveFitting.CurveSourceVerificationVerdict.VerifiedByRetention
	|| identityQuality.ObservationCount != 5
	|| identityQuality.Degree != 1
	|| identityQuality.ResidualRootMeanSquare != curveFit.ResidualRootMeanSquare)
{
	throw new InvalidOperationException("T7.4 identity-tier verification or the copied RMSE authority mismatched.");
}
CurveFitting.CurveFitQualityOptions curvePredicateSelection = new(CurveFitting.CurveFitQualitySelection.TotalSumOfSquares, CurveFitting.CurveSourceVerificationMode.ConsistencyPredicate);
CurveFitting.CurveFitQualityResult predicateQuality = Require(new CurveFitting.CurveFitQualityAnalyzer().Analyze(
	curveFit,
	new CurveFitting.ObservationSet([0d, 1d, 2d, 3d, 4d], [1.5d, 1.5d, 2.5d, 4.5d, 5d], "sample", "unit"),
	curvePredicateSelection,
	extendedContext));
if (predicateQuality.SourceVerification != CurveFitting.CurveSourceVerificationVerdict.ConsistentNotVerified)
{
	throw new InvalidOperationException("T7.4 predicate-tier verification did not report the weakened verdict.");
}
Console.WriteLine($"T7.4 goodness-of-fit: residual pair SSE={pairQuality.SumOfResidualSquares.Value:R} MAE={pairQuality.MeanAbsoluteError.Value:R}; identity tier verdict={identityQuality.SourceVerification} SST={identityQuality.TotalSumOfSquares.Value:R} R2={identityQuality.CoefficientOfDetermination.Value:R} RMS={identityQuality.ResidualRootMeanSquare:R}; predicate tier verdict={predicateQuality.SourceVerification}");
Console.WriteLine("External package consumer passed using package references only.");
static T Require<T>(NumericResult<T> result)
{
	if (!result.IsSuccess)
	{
		throw new InvalidOperationException($"{result.ErrorCode}: {result.ErrorMessage}");
	}
	return result.Value;
}
'@
	Set-Content -LiteralPath (Join-Path $consumerRoot 'Program.cs') -Value $consumerProgram -Encoding utf8

	Invoke-Dotnet @('restore', (Join-Path $consumerRoot 'ExternalConsumer.csproj'), '--packages', $packageCache, '--source', $packageFeed)
	foreach ($packageId in @('tensorspace.core', 'tensorspace.signalprocessing', 'tensorspace.serialization.json', 'mathnet.numerics')) {
		if (-not (Test-Path -LiteralPath (Join-Path $packageCache $packageId))) {
			throw "Isolated package cache is missing consumed package $packageId."
		}
	}
	Invoke-Dotnet @('build', (Join-Path $consumerRoot 'ExternalConsumer.csproj'), '-c', 'Release', '--no-restore')
	Invoke-Dotnet @('run', '--project', (Join-Path $consumerRoot 'ExternalConsumer.csproj'), '-c', 'Release', '--no-build')
	Write-Output "External consumer completed. Isolated package cache: $packageCache"
}
finally {
	if (-not $KeepArtifacts -and (Test-Path -LiteralPath $temporaryRoot)) {
		$resolvedTemporaryRoot = (Resolve-Path -LiteralPath $temporaryRoot).Path
		$resolvedTempBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
		if (-not $resolvedTemporaryRoot.StartsWith($resolvedTempBase, [System.StringComparison]::OrdinalIgnoreCase)) {
			throw "Refusing to remove a path outside the system temporary directory: $resolvedTemporaryRoot"
		}
		Remove-Item -LiteralPath $resolvedTemporaryRoot -Recurse -Force
	}
}
