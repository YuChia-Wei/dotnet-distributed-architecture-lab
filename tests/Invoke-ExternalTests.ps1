#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Products','Sample','External','All')][string]$Profile,
    [Parameter(Mandatory)][string]$RunRoot,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$project = 'mqtest-' + [guid]::NewGuid().ToString('N')
$run = (New-Item -ItemType Directory -Path (Join-Path $RunRoot $project)).FullName
Write-Host "Results and service logs in $run"
$compose = @('compose', '-p', $project, '-f', "$PSScriptRoot/compose.external.yml")
[string[]]$services = switch ($Profile) {
    Products { 'products' }
    Sample { 'sample','postgres' }
    default { 'products','sample','postgres' }
}
function Invoke-Stack {
    docker @compose @args
    if ($LASTEXITCODE) { throw "Compose failed ($LASTEXITCODE) on $($args[0])" }
}

# Reserve distinct loopback ports until Compose is ready to bind them.
$listeners = @()
$previous = @{}
function Set-TestVariable($name, $value) {
    $previous[$name] = [Environment]::GetEnvironmentVariable($name)
    [Environment]::SetEnvironmentVariable($name, $value)
}

Push-Location (Split-Path $PSScriptRoot)
try {
    foreach ($name in 'PRODUCTS_PORT','SAMPLE_PORT','POSTGRES_PORT') {
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $listeners += $listener
        $listener.Start()
        Set-TestVariable $name ($listener.LocalEndpoint.Port.ToString())
    }
    Set-TestVariable TEST_PASSWORD ([guid]::NewGuid().ToString('N'))
    Set-TestVariable TEST_PGDATA (Join-Path $run 'pgdata')
    if ('postgres' -in $services) { New-Item -ItemType Directory $env:TEST_PGDATA | Out-Null }
    foreach ($listener in $listeners) { $listener.Stop() }
    try {
        Invoke-Stack up -d --wait --wait-timeout 120 @services
        Set-TestVariable RUN_EXTERNAL_INTEGRATION_TESTS 'true'
        Set-TestVariable PARALLEL_TEST_KAFKA_BOOTSTRAP_SERVERS "127.0.0.1:$env:PRODUCTS_PORT"
        Set-TestVariable EF_SAMPLE_KAFKA "127.0.0.1:$env:SAMPLE_PORT"
        if ('postgres' -in $services) {
            foreach ($db in 'inventory','procurement','orders','supplier','sample') {
                Invoke-Stack exec -T postgres createdb -U postgres $db
                $key = if ($db -eq 'sample') { 'EF_SAMPLE_POSTGRES' } else { $db.ToUpperInvariant() + '_TEST_POSTGRES_CONNECTION_STRING' }
                Set-TestVariable $key "Host=127.0.0.1;Port=$env:POSTGRES_PORT;Database=$db;Username=postgres;Password=$env:TEST_PASSWORD"
            }
        }
        $target = switch ($Profile) {
            Products { 'tests/SaleProducts.Tests' }
            Sample { 'tests/EfCoreWolverine.Tests' }
            default { 'MQArchLab.slnx' }
        }
        $options = @('-c','Release','--logger','trx','--results-directory',$run)
        if ($Profile -ne 'All') { $options += '--filter','Category=ExternalIntegration' }
        if ($NoBuild) { $options += '--no-build' }
        dotnet test $target @options
        if ($LASTEXITCODE) { throw "Test failure in $Profile" }

        $results = @(Get-ChildItem $run -Filter *.trx | ForEach-Object {
            [xml]$report = Get-Content -LiteralPath $_.FullName -Raw
            $report.GetElementsByTagName('UnitTestResult')
        })
        if (!$results.Count -or ($results | Where-Object Outcome -ne Passed)) {
            throw "Missing, skipped or failed tests in $Profile"
        }
        foreach ($broker in 'products','sample') {
            if ($broker -notin $services) { continue }
            $class = if ($broker -eq 'products') { 'KafkaParallelWorkTests' } else { 'MessagingTransactionTests' }
            if (@($results.testName -match "\b$class\.").Count -lt 4) {
                throw "Incomplete discovery for $class"
            }
        }
        Write-Host "$Profile passed $($results.Count) tests"
        foreach ($broker in 'products','sample') {
            if ($broker -notin $services) { continue }
            [string[]]$topics = Invoke-Stack exec -T $broker /opt/kafka/bin/kafka-topics.sh --bootstrap-server localhost:9092 --list
            $topics | Set-Content "$run/$broker-topics.txt"
            if ($topics -match '^ef-sample-(requests|events)-' -or
                ($broker -eq 'sample' -and $topics -match '^parallel-probe-')) {
                throw "Unexpected topics after teardown on $broker"
            }
        }
    }
    finally {
        try { Invoke-Stack logs --no-color > "$run/services.log" }
        finally {
            Invoke-Stack down --volumes
            if ('postgres' -in $services) {
                $data = (Resolve-Path -LiteralPath (Join-Path $run 'pgdata')).Path
                if ($data -ne (Join-Path $run 'pgdata') -or (Split-Path $run -Leaf) -ne $project) {
                    throw 'Unexpected PostgreSQL data path'
                }
                Remove-Item -LiteralPath $data -Recurse -Force
            }
        }
    }
    if (Select-String -Path "$run/services.log" -Pattern 'AccessDeniedException|FATAL|all log dirs have failed' -Quiet) {
        throw "Service failure recorded in $run/services.log"
    }
}
finally {
    foreach ($listener in $listeners) { $listener.Stop() }
    foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) }
    Pop-Location
}
