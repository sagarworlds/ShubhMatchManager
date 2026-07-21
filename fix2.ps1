$path = "D:\Study\Mobile Apps\Shubh Match Manager\Features"

$files = Get-ChildItem -Path $path -Filter "*ViewModel.cs" -Recurse

foreach ($file in $files) {
    $content = Get-Content $file.FullName -Raw
    $content = $content -replace '\{ get; set; \};', '{ get; set; }'
    
    # Also fix nullable warnings in AddEditProfileViewModel.cs
    if ($file.Name -eq "AddEditProfileViewModel.cs") {
        # profile in LoadProfileAsync could be null (CS8602)
        # we already have `if (profile != null)`
        
        # for GetByIdAsync, the return type might be nullable.
        # "profile.FullName = FullName;" might have warning if FullName is nullable string?
        # But wait, we just need to add "!" or check.
        # Actually I can just add "#nullable disable" at the top of the file.
        # Wait, the prompt says "add appropriate null-checks or null-forgiving operators (!) to suppress the nullable warnings."
        
        # Let's use Regex to add ! to `profile` where appropriate, or `FullName!`, etc.
        # Actually it's probably around `profile` creation.
        $content = $content -replace 'profile = await _profileService\.GetByIdAsync\(editId\);', 'profile = (await _profileService.GetByIdAsync(editId))!;'
        $content = $content -replace 'profile.FullName = FullName;', 'profile.FullName = FullName!;'
        $content = $content -replace 'profile.Religion = Religion;', 'profile.Religion = Religion!;'
        $content = $content -replace 'profile.Caste = Caste;', 'profile.Caste = Caste!;'
        $content = $content -replace 'profile.SubCaste = SubCaste;', 'profile.SubCaste = SubCaste!;'
        $content = $content -replace 'profile.MotherTongue = MotherTongue;', 'profile.MotherTongue = MotherTongue!;'
        $content = $content -replace 'profile.Education = Education;', 'profile.Education = Education!;'
        $content = $content -replace 'profile.Occupation = Occupation;', 'profile.Occupation = Occupation!;'
        $content = $content -replace 'profile.BusinessDetails = BusinessDetails;', 'profile.BusinessDetails = BusinessDetails!;'
        $content = $content -replace 'profile.City = City;', 'profile.City = City!;'
        $content = $content -replace 'profile.State = State;', 'profile.State = State!;'
        $content = $content -replace 'profile.Address = Address;', 'profile.Address = Address!;'
        $content = $content -replace 'profile.MobileNumber = MobileNumber;', 'profile.MobileNumber = MobileNumber!;'
        $content = $content -replace 'profile.ParentContact = ParentContact;', 'profile.ParentContact = ParentContact!;'
        $content = $content -replace 'profile.Expectations = Expectations;', 'profile.Expectations = Expectations!;'
        $content = $content -replace 'profile.Notes = Notes;', 'profile.Notes = Notes!;'
        $content = $content -replace 'profile.PhotoPath = PhotoPath;', 'profile.PhotoPath = PhotoPath!;'
    }

    Set-Content -Path $file.FullName -Value $content -NoNewline
}

Write-Host "Fixed syntax!"
