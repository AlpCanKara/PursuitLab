# Serves the repository folder on http://localhost:8642/ for the web tests (localhost only).
# Usage: powershell -ExecutionPolicy Bypass -File development\Serve.ps1
param([int]$Port = 8642)
$root = Split-Path -Parent $PSScriptRoot
$types = @{ '.html'='text/html; charset=utf-8'; '.js'='text/javascript; charset=utf-8'; '.css'='text/css; charset=utf-8';
    '.json'='application/json; charset=utf-8'; '.tsv'='text/plain; charset=utf-8'; '.png'='image/png'; '.jpg'='image/jpeg'; '.svg'='image/svg+xml'; '.zip'='application/zip' }
$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("http://localhost:$Port/")
$listener.Start()
Write-Host "http://localhost:$Port/ hazır ($root)"
try {
    while ($listener.IsListening) {
        $context = $listener.GetContext()
        try {
        $path = [Uri]::UnescapeDataString($context.Request.Url.AbsolutePath.TrimStart('/'))
        if ($path -eq "" -or $path.EndsWith("/")) { $path += "index.html" }
        $file = [IO.Path]::GetFullPath((Join-Path $root $path))
        $response = $context.Response
        if (-not $file.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path $file -PathType Leaf)) {
            $response.StatusCode = 404
        } else {
            $ext = [IO.Path]::GetExtension($file).ToLowerInvariant()
            $response.ContentType = if ($types.ContainsKey($ext)) { $types[$ext] } else { 'application/octet-stream' }
            $response.Headers.Add('Cache-Control', 'no-store')
            $bytes = [IO.File]::ReadAllBytes($file)
            $response.OutputStream.Write($bytes, 0, $bytes.Length)
        }
        $response.Close()
        } catch { Write-Host ("İstek yarıda kaldı: " + $_.Exception.Message) }
    }
} finally { $listener.Stop() }
