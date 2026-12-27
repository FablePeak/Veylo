param(
    [Parameter(Mandatory)] [string] $Program,
    [Parameter(Mandatory)] [string] $Output
)

$ErrorActionPreference = 'Stop'
$source = [IO.File]::OpenRead($Program)
try {
    $target = [IO.File]::Create($Output)
    try {
        $gzip = [IO.Compression.GZipStream]::new($target, [IO.Compression.CompressionLevel]::SmallestSize)
        try { $source.CopyTo($gzip) }
        finally { $gzip.Dispose() }
    }
    finally { $target.Dispose() }
}
finally { $source.Dispose() }
