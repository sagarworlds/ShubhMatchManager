$path = "D:\Study\Mobile Apps\Shubh Match Manager\Features"

$files = Get-ChildItem -Path $path -Filter "*ViewModel.cs" -Recurse

foreach ($file in $files) {
    $content = Get-Content $file.FullName -Raw
    
    # Add = ""; to uninitialized string properties
    $content = [System.Text.RegularExpressions.Regex]::Replace($content, 'public partial string (\w+) \{ get; set; \}(?! =)', 'public partial string $1 { get; set; } = "";')
    
    Set-Content -Path $file.FullName -Value $content -NoNewline
}

Write-Host "Fixed string defaults!"
