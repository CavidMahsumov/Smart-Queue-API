# Concurrency testi: N müştəri əlavə edir, sonra N ədəd POST /api/queue/next
# sorğusunu EYNİ ANDA göndərir və heç bir müştərinin iki dəfə çağırılmadığını yoxlayır.
#
# İstifadə:  powershell -File tests/concurrency-test.ps1 [-BaseUrl http://localhost:5097] [-Count 50]

param(
    [string]$BaseUrl = "http://localhost:5097",
    [int]$Count = 50
)

Add-Type -AssemblyName System.Net.Http
$client = New-Object System.Net.Http.HttpClient
$queue = "$BaseUrl/api/queue"

# 1) Əvvəlki gözləyənləri təmizlə ki, test təmiz başlasın
while ($true) {
    $r = $client.PostAsync("$queue/next", $null).Result
    if ($r.StatusCode -eq 'NotFound') { break }
}

# 2) N müştəri əlavə et
1..$Count | ForEach-Object {
    $body = New-Object System.Net.Http.StringContent("{`"name`":`"Test $_`"}", [Text.Encoding]::UTF8, "application/json")
    $client.PostAsync($queue, $body).Result | Out-Null
}
Write-Host "$Count müştəri növbəyə əlavə olundu."

# 3) N ədəd /next sorğusunu eyni anda göndər
$tasks = 1..$Count | ForEach-Object { $client.PostAsync("$queue/next", $null) }
[System.Threading.Tasks.Task]::WaitAll($tasks)

$ids = @()
foreach ($t in $tasks) {
    $res = $t.Result
    if ($res.IsSuccessStatusCode) {
        $ids += ($res.Content.ReadAsStringAsync().Result | ConvertFrom-Json).id
    }
}

$unique = ($ids | Sort-Object -Unique).Count

# 4) Son vəziyyət: eyni anda yalnız 1 müştəri Serving olmalıdır, qalanları Completed
$serving = 0
foreach ($id in $ids) {
    $c = $client.GetStringAsync("$queue/$id").Result | ConvertFrom-Json
    if ($c.status -eq 'Serving') { $serving++ }
}

Write-Host "Paralel /next sorğusu : $Count"
Write-Host "Çağırılan müştəri     : $($ids.Count)"
Write-Host "Unikal müştəri        : $unique"
Write-Host "Hazırda Serving       : $serving (gözlənilən: 1)"

if ($ids.Count -eq $Count -and $unique -eq $Count -and $serving -eq 1) {
    Write-Host "UĞURLU: heç bir müştəri iki dəfə çağırılmadı, yalnız 1 müştəri xidmətdədir." -ForegroundColor Green
    exit 0
} else {
    Write-Host "XƏTA: təkrar çağırılan müştəri var!" -ForegroundColor Red
    exit 1
}
