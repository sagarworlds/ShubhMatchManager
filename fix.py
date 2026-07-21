import os
import re

base_path = r"D:\Study\Mobile Apps\Shubh Match Manager\Features"

def pascal_case(s):
    s = s.lstrip('_')
    if not s: return s
    return s[0].upper() + s[1:]

def fix_observable_property():
    pattern = re.compile(r'\[ObservableProperty\]\s*private\s+([a-zA-Z0-9<>\?_\[\]]+)\s+_*([a-zA-Z0-9_]+)\s*(=[^;]+)?\s*;')
    for root, dirs, files in os.walk(base_path):
        for file in files:
            if file.endswith('ViewModel.cs'):
                filepath = os.path.join(root, file)
                with open(filepath, 'r', encoding='utf-8') as f:
                    content = f.read()
                
                def replacer(match):
                    typ = match.group(1)
                    field_name = match.group(2)
                    default_val = match.group(3) or ''
                    prop_name = pascal_case(field_name)
                    return f"[ObservableProperty]\n    public partial {typ} {prop_name} {{ get; set; }}{default_val};"

                new_content = pattern.sub(replacer, content)
                
                new_content = new_content.replace('DisplayAlert(', 'DisplayAlertAsync(')
                new_content = new_content.replace('Page.DisplayAlert(', 'Page.DisplayAlertAsync(')
                new_content = new_content.replace('Shell.Current.DisplayAlert(', 'Shell.Current.DisplayAlertAsync(')
                new_content = new_content.replace('DisplayAlertAsyncAsync', 'DisplayAlertAsync')
                
                if new_content != content:
                    with open(filepath, 'w', encoding='utf-8') as f:
                        f.write(new_content)
                    print(f"Updated {filepath}")

fix_observable_property()

# FIX 2
lock_vm = os.path.join(base_path, "Lock", "LockViewModel.cs")
if os.path.exists(lock_vm):
    with open(lock_vm, 'r', encoding='utf-8') as f:
        content = f.read()
    content = content.replace('private readonly object _dbContext;', 'private readonly AppDbContext _db;')
    content = content.replace('object dbContext', 'AppDbContext db')
    content = content.replace('_dbContext = dbContext;', '_db = db;')
    if 'using ShubhMatchManager.Data;' not in content:
        content = 'using ShubhMatchManager.Data;\n' + content
    with open(lock_vm, 'w', encoding='utf-8') as f:
        f.write(content)

# FIX 4
add_edit_vm = os.path.join(base_path, "Profiles", "AddEditProfileViewModel.cs")
if os.path.exists(add_edit_vm):
    with open(add_edit_vm, 'r', encoding='utf-8') as f:
        content = f.read()
    content = re.sub(r'var photo = await MediaPicker\.PickPhotoAsync\((.*?)\);', r'var photos = await MediaPicker.PickPhotosAsync(\1);\n        var photo = photos?.FirstOrDefault();', content)
    content = re.sub(r'var photo = await MediaPicker\.Default\.PickPhotoAsync\((.*?)\);', r'var photos = await MediaPicker.Default.PickPhotosAsync(\1);\n        var photo = photos?.FirstOrDefault();', content)
    with open(add_edit_vm, 'w', encoding='utf-8') as f:
        f.write(content)

# FIX 5
def fix_xaml(path):
    if not os.path.exists(path): return
    with open(path, 'r', encoding='utf-8') as f:
        content = f.read()
    content = content.replace('<Frame', '<Border').replace('</Frame>', '</Border>')
    content = re.sub(r'\s*HasShadow="[^"]*"', '', content)
    content = re.sub(r'\s*BorderColor="[^"]*"', '', content)
    with open(path, 'w', encoding='utf-8') as f:
        f.write(content)

fix_xaml(os.path.join(base_path, "Reports", "ReportsPage.xaml"))
fix_xaml(os.path.join(base_path, "Search", "SearchPage.xaml"))

# FIX 6
profile_list_page = os.path.join(base_path, "Profiles", "ProfileListPage.xaml")
if os.path.exists(profile_list_page):
    with open(profile_list_page, 'r', encoding='utf-8') as f:
        content = f.read()
    content = content.replace('VerticalOptions="FillAndExpand"', 'VerticalOptions="Fill"')
    content = content.replace('HorizontalOptions="FillAndExpand"', 'HorizontalOptions="Fill"')
    with open(profile_list_page, 'w', encoding='utf-8') as f:
        f.write(content)
