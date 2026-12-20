<#
.SYNOPSIS
  Xuất kết quả các lần chạy /OcrLab từ database ra CSV (bỏ cột riêng tư) để lưu vào repo.

.DESCRIPTION
  Chạy bằng Windows PowerShell (System.Data.SqlClient). Chuỗi kết nối lấy từ biến môi trường,
  KHÔNG ghi cứng trong file. Chỉ đọc (SELECT), không sửa database.

  Xuất ra thư mục OutDir:
    run<ID>-results.csv   bảng OcrTestResults của từng RunId
    run<ID>-samples.csv   bảng OcrTestSamples tại thời điểm xuất (đáp án như lúc này; xuất NGAY sau lần chạy,
                          trước khi sửa đáp án, nếu muốn lưu đáp án đúng như lúc chạy)
    runs.csv              các dòng OcrTestRuns của những RunId đã nêu
  Bỏ cột: CreatedByUserId (mọi bảng), StoredFileName (OcrTestSamples).

.PARAMETER RunId
  Một hoặc nhiều Id của OcrTestRuns, ví dụ 1,2.

.PARAMETER OutDir
  Thư mục đích, ví dụ docs/notes/raw/ocr-runs/2026-12-20 (tạo nếu chưa có).

.PARAMETER ConnectionStringEnv
  Tên biến môi trường chứa chuỗi kết nối SQL Server. Mặc định CS.

.EXAMPLE
  $env:CS = '<chuỗi kết nối, lấy từ nơi giữ secret>'
  powershell -File tools/ocr-runs/export.ps1 -RunId 1,2 -OutDir docs/notes/raw/ocr-runs/2026-12-20
#>
param(
    # Chuỗi "1,2" hoặc mảng đều được (powershell -File truyền "1,2" thành một chuỗi).
    [Parameter(Mandatory = $true)][string[]]$RunId,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$ConnectionStringEnv = 'CS'
)

$ErrorActionPreference = 'Stop'
$RunId = @($RunId | ForEach-Object { $_ -split ',' } | Where-Object { $_.Trim() } | ForEach-Object { [int]$_.Trim() })
$cs = [Environment]::GetEnvironmentVariable($ConnectionStringEnv)
if ([string]::IsNullOrWhiteSpace($cs)) {
    throw "Biến môi trường $ConnectionStringEnv trống: đặt chuỗi kết nối trước khi chạy (không ghi vào file)."
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# Cột riêng tư không bao giờ được ghi ra CSV.
$privateColumns = @('CreatedByUserId', 'StoredFileName')

function Invoke-Query([System.Data.SqlClient.SqlConnection]$conn, [string]$sql) {
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = $sql
    $cmd.CommandTimeout = 120
    $da = New-Object System.Data.SqlClient.SqlDataAdapter($cmd)
    $t = New-Object System.Data.DataTable
    [void]$da.Fill($t)
    # Dấu phẩy trước $t để PowerShell không tự bung DataTable thành từng dòng.
    return , $t
}

function Save-Csv($table, [string]$path) {
    $keep = @($table.Columns | Where-Object { $privateColumns -notcontains $_.ColumnName } | ForEach-Object { $_.ColumnName })
    $table | Select-Object -Property $keep | Export-Csv -NoTypeInformation -Encoding UTF8 -Path $path
    Write-Host ("{0}: {1} dòng, {2} cột" -f $path, $table.Rows.Count, $keep.Count)
}

$conn = New-Object System.Data.SqlClient.SqlConnection($cs)
$conn.Open()
try {
    $ids = ($RunId | ForEach-Object { [int]$_ }) -join ','   # ép int: không chèn chuỗi lạ vào SQL

    foreach ($id in $RunId) {
        $t = Invoke-Query $conn "SELECT * FROM OcrTestResults WHERE RunId = $([int]$id) ORDER BY Id"
        Save-Csv $t (Join-Path $OutDir "run$id-results.csv")
        $s = Invoke-Query $conn 'SELECT * FROM OcrTestSamples ORDER BY Id'
        Save-Csv $s (Join-Path $OutDir "run$id-samples.csv")
    }

    $r = Invoke-Query $conn "SELECT * FROM OcrTestRuns WHERE Id IN ($ids) ORDER BY Id"
    Save-Csv $r (Join-Path $OutDir 'runs.csv')
}
finally {
    $conn.Close()
}
Write-Host 'Xong. Kiểm tra không còn id người dùng / tên file lưu trước khi commit.'
