# Creates the Content Safety blocklist with Contoso Level 3 terms, signed in with az login.
param(
    [Parameter(Mandatory)] [string] $Endpoint,          # https://<resource>.cognitiveservices.azure.com
    [string] $BlocklistName = "contoso-level3-terms"
)

$token = az account get-access-token --resource https://cognitiveservices.azure.com --query accessToken -o tsv
$headers = @{ Authorization = "Bearer $token" }
$base = "$($Endpoint.TrimEnd('/'))/contentsafety/text/blocklists/$BlocklistName"
$apiVersion = "api-version=2024-09-01"

Invoke-RestMethod -Method Patch -Uri "$base`?$apiVersion" -Headers $headers -ContentType "application/json" `
    -Body (@{ description = "Contoso Level 3 terms" } | ConvertTo-Json)

$items = @("engineering specification", "proprietary manufacturing technique") |
    ForEach-Object { @{ text = $_; description = "Contoso Level 3" } }

Invoke-RestMethod -Method Post -Uri "$base`:addOrUpdateBlocklistItems?$apiVersion" -Headers $headers -ContentType "application/json" `
    -Body (@{ blocklistItems = $items } | ConvertTo-Json -Depth 3)
