$path = "D:\Study\Mobile Apps\Shubh Match Manager\Features"

# FIX 1 & 3
$files = Get-ChildItem -Path $path -Filter "*ViewModel.cs" -Recurse

foreach ($file in $files) {
    $content = Get-Content $file.FullName -Raw

    # FIX 1
    $content = [System.Text.RegularExpressions.Regex]::Replace($content, '\[ObservableProperty\]\s*private\s+([\w<>\?\[\]]+)\s+_*([a-zA-Z0-9])([\w]*)\s*(=[^;]+)?\s*;', 
        { param($m) 
          $type = $m.Groups[1].Value
          $firstLetter = $m.Groups[2].Value.ToUpper()
          $restOfName = $m.Groups[3].Value
          $default = $m.Groups[4].Value
          
          return "[ObservableProperty]`r`n    public partial $($type) $($firstLetter)$($restOfName) { get; set; }$($default);"
        })

    # FIX 3
    $content = $content -replace 'Shell\.Current\.DisplayAlert\(', 'Shell.Current.DisplayAlertAsync('
    $content = $content -replace 'Page\.DisplayAlert\(', 'Page.DisplayAlertAsync('
    $content = $content -replace 'DisplayAlert\(', 'DisplayAlertAsync('
    $content = $content -replace 'DisplayAlertAsyncAsync', 'DisplayAlertAsync'

    Set-Content -Path $file.FullName -Value $content -NoNewline
}

# FIX 2
$lockVm = "D:\Study\Mobile Apps\Shubh Match Manager\Features\Lock\LockViewModel.cs"
if (Test-Path $lockVm) {
    $lockContent = Get-Content $lockVm -Raw
    $lockContent = $lockContent -replace 'private readonly object _dbContext;', 'private readonly AppDbContext _db;'
    $lockContent = $lockContent -replace 'object dbContext', 'AppDbContext db'
    $lockContent = $lockContent -replace '_dbContext = dbContext;', '_db = db;'
    if (-not $lockContent.Contains("using ShubhMatchManager.Data;")) {
        $lockContent = "using ShubhMatchManager.Data;`r`n" + $lockContent
    }
    Set-Content -Path $lockVm -Value $lockContent -NoNewline
}

# FIX 4
$addEditVm = "D:\Study\Mobile Apps\Shubh Match Manager\Features\Profiles\AddEditProfileViewModel.cs"
if (Test-Path $addEditVm) {
    $addEditContent = Get-Content $addEditVm -Raw
    $addEditContent = [System.Text.RegularExpressions.Regex]::Replace($addEditContent, 'var photo = await MediaPicker\.PickPhotoAsync\((.*?)\);', 'var photos = await MediaPicker.PickPhotosAsync($1);`r`n        var photo = photos?.FirstOrDefault();')
    $addEditContent = [System.Text.RegularExpressions.Regex]::Replace($addEditContent, 'var photo = await MediaPicker\.Default\.PickPhotoAsync\((.*?)\);', 'var photos = await MediaPicker.Default.PickPhotosAsync($1);`r`n        var photo = photos?.FirstOrDefault();')
    
    Set-Content -Path $addEditVm -Value $addEditContent -NoNewline
}

# FIX 5
$reportsPage = "D:\Study\Mobile Apps\Shubh Match Manager\Features\Reports\ReportsPage.xaml"
if (Test-Path $reportsPage) {
    $reportsContent = Get-Content $reportsPage -Raw
    $reportsContent = $reportsContent -replace '<Frame', '<Border'
    $reportsContent = $reportsContent -replace '</Frame>', '</Border>'
    $reportsContent = [System.Text.RegularExpressions.Regex]::Replace($reportsContent, '\s*HasShadow="[^"]*"', '')
    $reportsContent = [System.Text.RegularExpressions.Regex]::Replace($reportsContent, '\s*BorderColor="[^"]*"', '')
    Set-Content -Path $reportsPage -Value $reportsContent -NoNewline
}

$searchPage = "D:\Study\Mobile Apps\Shubh Match Manager\Features\Search\SearchPage.xaml"
if (Test-Path $searchPage) {
    $searchContent = Get-Content $searchPage -Raw
    $searchContent = $searchContent -replace '<Frame', '<Border'
    $searchContent = $searchContent -replace '</Frame>', '</Border>'
    $searchContent = [System.Text.RegularExpressions.Regex]::Replace($searchContent, '\s*HasShadow="[^"]*"', '')
    $searchContent = [System.Text.RegularExpressions.Regex]::Replace($searchContent, '\s*BorderColor="[^"]*"', '')
    Set-Content -Path $searchPage -Value $searchContent -NoNewline
}

# FIX 6
$profileListPage = "D:\Study\Mobile Apps\Shubh Match Manager\Features\Profiles\ProfileListPage.xaml"
if (Test-Path $profileListPage) {
    $plContent = Get-Content $profileListPage -Raw
    $plContent = $plContent -replace 'VerticalOptions="FillAndExpand"', 'VerticalOptions="Fill"'
    $plContent = $plContent -replace 'HorizontalOptions="FillAndExpand"', 'HorizontalOptions="Fill"'
    Set-Content -Path $profileListPage -Value $plContent -NoNewline
}

Write-Host "Done!"
