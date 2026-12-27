# Minimiza a janela do Claude antes de qualquer clique ou print na tela: ela tapa o HexaDraw e não aparece no print.
Add-Type -Namespace C -Name M -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr h, int c); [DllImport("user32.dll")] public static extern bool IsIconic(System.IntPtr h);'
Get-Process claude -EA 0 | Where-Object { $_.MainWindowHandle -ne 0 } | ForEach-Object { [void][C.M]::ShowWindow($_.MainWindowHandle, 6); Start-Sleep -Milliseconds 400; "claude $($_.Id) minimizado=$([C.M]::IsIconic($_.MainWindowHandle))" }
