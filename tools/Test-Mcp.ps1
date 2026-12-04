param(
    [string] $AppPath = (Join-Path $PSScriptRoot '../src/SnipNation/bin/Release/net10.0-windows10.0.22000.0/SnipNation.exe')
)

$ErrorActionPreference = 'Stop'
$testRoot = [IO.Directory]::CreateTempSubdirectory('snipnation-mcp-test-').FullName
$settings = 'HKCU:\Software\SnipNation'
$previousPreferences = Get-ItemPropertyValue -LiteralPath $settings -Name Preferences -ErrorAction SilentlyContinue
$changedFolder = $false
$child = $null
$requestId = 0

function Assert-Result([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
}

function Send-Message($Message) {
    $child.StandardInput.WriteLine((ConvertTo-Json -InputObject $Message -Compress -Depth 24))
    $child.StandardInput.Flush()
}

function Invoke-Request([string] $Method, [hashtable] $Params = @{}) {
    $script:requestId++
    Send-Message @{ jsonrpc = '2.0'; id = $script:requestId; method = $Method; params = $Params }
    do {
        $line = $child.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(20)).GetAwaiter().GetResult()
        if ($null -eq $line) {
            throw "The MCP server exited while handling $Method. $($stderr.GetAwaiter().GetResult())"
        }
        $message = ConvertFrom-Json -InputObject $line -AsHashtable
    } while ($message.method -and $null -eq $message.id)
    Assert-Result ($message.id -eq $script:requestId) "Unexpected MCP response for $Method."
    if ($message.error) { throw "MCP request $Method failed. $($message.error.message)" }
    return $message.result
}

function Invoke-Tool([string] $Name, [hashtable] $Arguments = @{}, [switch] $ExpectError) {
    $result = Invoke-Request 'tools/call' @{ name = $Name; arguments = $Arguments }
    if ($ExpectError) {
        Assert-Result ($result.isError -eq $true) "Expected an error from $Name."
    }
    elseif ($result.isError) {
        throw "MCP tool $Name failed. $($result.content[0].text)"
    }
    return $result
}

function Test-Preview([hashtable] $Result, [int] $Width, [int] $Height) {
    $preview = $Result.structuredContent.preview
    Assert-Result ($preview.width -eq $Width -and $preview.height -eq $Height) 'Unexpected preview dimensions.'
    $image = @($Result.content | Where-Object type -eq 'image')
    Assert-Result ($image.Count -eq 1 -and $image[0].mimeType -eq 'image/png') 'Expected an MCP PNG image.'
    $bytes = [Convert]::FromBase64String($image[0].data)
    Assert-Result ([Convert]::ToHexString($bytes[0..7]) -eq '89504E470D0A1A0A') 'Invalid PNG preview.'
}

try {
    $startInfo = [Diagnostics.ProcessStartInfo]::new((Resolve-Path -LiteralPath $AppPath).Path)
    $startInfo.ArgumentList.Add('--mcp')
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $child = [Diagnostics.Process]::Start($startInfo)
    $stderr = $child.StandardError.ReadToEndAsync()

    $server = Invoke-Request 'initialize' @{
        protocolVersion = '2025-11-25'; capabilities = @{}; clientInfo = @{ name = 'SnipNation test'; version = '1.0' }
    }
    Assert-Result ($server.serverInfo.name -eq 'SnipNation' -and $server.protocolVersion -eq '2025-11-25') 'MCP initialization failed.'
    Send-Message @{ jsonrpc = '2.0'; method = 'notifications/initialized' }

    $tools = (Invoke-Request 'tools/list').tools.name
    foreach ($name in @('list_capture_targets', 'capture_screenshot', 'import_image', 'get_screenshot', 'list_screenshots', 'edit_screenshot',
            'copy_screenshot', 'export_screenshot', 'list_presets', 'save_preset', 'get_workspace', 'set_capture_folder', 'open_editor')) {
        Assert-Result ($tools -contains $name) "Missing MCP tool $name."
    }
    $prompt = Invoke-Request 'prompts/get' @{
        name = 'create_guide'; arguments = @{ goal = 'Save a sample document'; outputFolder = $testRoot }
    }
    Assert-Result ($prompt.messages[0].content.text -like '*Save a sample document*') 'Guide prompt was not returned.'

    $folder = Join-Path $testRoot 'Captures'
    $changedFolder = $true
    $null = Invoke-Tool 'set_capture_folder' @{ path = $folder }
    Assert-Result ((Invoke-Tool 'get_workspace').structuredContent.captureFolder -eq $folder) 'The workspace was not saved.'
    $targets = (Invoke-Tool 'list_capture_targets').structuredContent
    $display = $targets.displays | Where-Object primary | Select-Object -First 1
    Assert-Result ($display.bounds.width -ge 320 -and $display.bounds.height -ge 200) 'A usable display is required.'
    $region = @{ x = $display.bounds.x; y = $display.bounds.y; width = 320; height = 200 }

    $capture = Invoke-Tool 'capture_screenshot' @{ target = 'region'; region = $region }
    Test-Preview $capture 320 200
    $id = $capture.structuredContent.screenshot.id
    $initialRevision = $capture.structuredContent.screenshot.revision
    $originalPath = Join-Path (Join-Path $folder $id) 'original.png'
    $originalHash = (Get-FileHash -LiteralPath $originalPath).Hash
    Assert-Result ((Invoke-Tool 'list_screenshots').structuredContent.screenshots[0].id -eq $id) 'The capture is missing from the gallery.'
    $framePresets = (Invoke-Tool 'list_presets' @{ kind = 'frame' }).structuredContent.presets
    Assert-Result ($framePresets.Count -eq 12 -and $framePresets[11].preset -eq 12 -and $framePresets[11].editable) 'The frame presets are unavailable.'
    $shapePresets = (Invoke-Tool 'list_presets' @{ kind = 'shape' }).structuredContent.presets
    Assert-Result ($shapePresets.Count -eq 12 -and $shapePresets[8].style.frame -eq 'triangle') 'The filled shape presets are unavailable.'
    Assert-Result ((Invoke-Tool 'list_presets').structuredContent.presets.Count -eq 144) 'The preset list should contain twelve presets for each tool.'
    $obscurePresets = (Invoke-Tool 'list_presets' @{ kind = 'obscure' }).structuredContent.presets
    $filterNames = @($obscurePresets.style.filter | Sort-Object -Unique)
    Assert-Result ($obscurePresets.Count -eq 12 -and $filterNames.Count -eq 6 -and $filterNames -notcontains 'cover') 'Obscure presets should contain only blur and pixelation filters.'
    $null = Invoke-Tool 'save_preset' @{ kind = 'obscure'; preset = 5; style = @{ filter = 'cover' } } -ExpectError
    $null = Invoke-Tool 'save_preset' @{ kind = 'obscure'; preset = 5; style = @{ filter = 'pixelate'; size = 1001 } } -ExpectError
    $null = Invoke-Tool 'save_preset' @{ kind = 'obscure'; preset = 5; style = @{ filter = 'pixelate'; size = 0 } }
    $savedPresets = (Invoke-Tool 'list_presets' @{ kind = 'obscure' }).structuredContent.presets
    Assert-Result ($savedPresets[4].style.size -eq 0) 'The zero-pixel filter strength was not saved.'
    $controlPresets = (Invoke-Tool 'list_presets' @{ kind = 'control' }).structuredContent.presets
    $controlShapes = @($controlPresets.style.control.shape | Sort-Object -Unique)
    Assert-Result ($controlPresets.Count -eq 12 -and $controlShapes.Count -eq 12) 'The Windows control shapes are unavailable.'
    $null = Invoke-Tool 'save_preset' @{ kind = 'control'; preset = 8; style = @{ control = @{ percent = 101 } } } -ExpectError

    $operations = @(
        @{ action = 'crop'; region = @{ x = 10; y = 10; width = 280; height = 170 } }
        @{ action = 'add'; annotation = @{ kind = 'frame'; preset = 12; points = @(@{ x = 50; y = 42 }, @{ x = 185; y = 105 }); style = @{ color = '#4D6CEE' } } }
        @{ action = 'add'; annotation = @{ kind = 'number'; points = @(@{ x = 24; y = 40 }, @{ x = 53; y = 50 }) } }
        @{ action = 'add'; annotation = @{ kind = 'arrow'; points = @(@{ x = 210; y = 76 }, @{ x = 190; y = 76 }); style = @{ arrowhead = 'curved' } } }
        @{ action = 'add'; annotation = @{ kind = 'line'; points = @(@{ x = 50; y = 110 }, @{ x = 185; y = 110 }) } }
        @{ action = 'add'; annotation = @{ kind = 'highlight'; points = @(@{ x = 53; y = 60 }, @{ x = 170; y = 90 }) } }
        @{ action = 'add'; annotation = @{ kind = 'freehand'; points = @(@{ x = 205; y = 95 }, @{ x = 232; y = 107 }, @{ x = 244; y = 86 }) } }
        @{ action = 'add'; annotation = @{ kind = 'text'; text = 'Save the document'; textWidth = 100; textHeight = 32; points = @(@{ x = 30; y = 130 }); style = @{ size = 18; outline = $true } } }
        @{ action = 'add'; annotation = @{ kind = 'obscure'; preset = 9; points = @(@{ x = 140; y = 130 }, @{ x = 220; y = 155 }); style = @{ filter = 'pixelate'; size = 1 }; transform = @{ m11 = 1; m12 = 0; m21 = 0; m22 = 1; x = 10; y = 4 } } }
        @{ action = 'add'; annotation = @{ kind = 'control'; preset = 5; text = 'Keep a copy'; points = @(@{ x = 24; y = 70 }, @{ x = 143; y = 99 }); style = @{ control = @{ checked = $true } } } }
        @{ action = 'add'; annotation = @{ kind = 'speechBubble'; points = @(@{ x = 130; y = 10 }, @{ x = 260; y = 43 }, @{ x = 170; y = 55 }); style = @{ bubble = 'cloud' } } }
        @{ action = 'add'; annotation = @{ kind = 'eraser'; points = @(@{ x = 10; y = 10 }, @{ x = 46; y = 10 }) } }
        @{ action = 'add'; annotation = @{ kind = 'shape'; points = @(@{ x = 190; y = 98 }, @{ x = 262; y = 144 }); style = @{ frame = 'hexagon'; color = '#802D70E8' } } }
    )
    $edited = Invoke-Tool 'edit_screenshot' @{ id = $id; revision = $initialRevision; operations = $operations }
    Test-Preview $edited 280 170
    $document = $edited.structuredContent.screenshot
    Assert-Result ($document.annotations.Count -eq 12 -and $document.nextNumber -eq 2) 'The annotations were not saved.'
    Assert-Result ($document.annotations[0].preset -eq 12) 'The twelfth preset was not saved with the annotation.'
    Assert-Result ($document.annotations[0].style.color -eq '#FF4D6CEE') 'The custom color was not applied.'
    Assert-Result ($document.annotations[7].style.size -eq 1) 'The one-pixel filter strength was not saved.'
    Assert-Result ($document.annotations[8].style.control.shape -ceq 'checkBox' -and $document.annotations[8].style.control.checked -eq $true) 'The selected check box did not retain its shape and state.'
    Assert-Result ($document.annotations[11].kind -eq 'shape' -and $document.annotations[11].style.frame -eq 'hexagon' -and
        $document.annotations[11].style.color -eq '#802D70E8') 'The filled shape lost its geometry or opacity.'
    Assert-Result ($document.annotations[6].textWidth -eq 100 -and $document.annotations[6].textHeight -eq 32 -and
        $document.annotations[9].style.bubble -eq 'cloud' -and $document.annotations[9].text -eq '' -and
        $document.annotations[10].kind -eq 'eraser') 'The text dimensions, blank cloud bubble, or eraser stroke was lost.'

    $changes = @(
        @{ action = 'update'; index = 0; annotation = @{ style = @{ frame = 'ellipse'; size = 6 } } }
        @{ action = 'update'; index = 7; annotation = @{ style = @{ filter = 'gaussianBlur'; size = 3 } } }
        @{ action = 'update'; index = 8; annotation = @{ text = 'Keep an original'; style = @{ control = @{ checked = $false } } } }
        @{ action = 'update'; index = 9; annotation = @{ text = 'Choose Save'; style = @{ bubble = 'burst' } } }
        @{ action = 'remove'; index = 4 }
    )
    $edited = Invoke-Tool 'edit_screenshot' @{ id = $id; revision = $document.revision; operations = $changes; includePreview = $false }
    $document = $edited.structuredContent.screenshot
    Assert-Result ($document.annotations.Count -eq 11 -and $document.annotations[0].style.frame -eq 'ellipse') 'An update or removal failed.'
    Assert-Result ($document.annotations[6].style.filter -eq 'gaussianBlur' -and $document.annotations[6].transform.x -eq 10) 'Editing the filter lost the region or its transform.'
    Assert-Result ($document.annotations[7].text -eq 'Keep an original' -and $document.annotations[7].style.control.checked -eq $false) 'Editing the check box did not update its caption and state.'
    Assert-Result ($document.annotations[8].text -eq 'Choose Save' -and $document.annotations[8].style.bubble -eq 'burst') 'Editing the speech bubble did not update its text and shape.'
    $reset = @(@{ action = 'reset' })
    $preview = Invoke-Tool 'edit_screenshot' @{ id = $id; revision = $document.revision; operations = $reset; save = $false }
    Test-Preview $preview 320 200
    $null = Invoke-Tool 'edit_screenshot' @{ id = $id; revision = $initialRevision; operations = $reset } -ExpectError
    $invalid = @(@{ action = 'remove'; index = 2 }, @{ action = 'crop'; region = @{ x = 0; y = 0; width = 400; height = 300 } })
    $null = Invoke-Tool 'edit_screenshot' @{ id = $id; revision = $document.revision; operations = $invalid } -ExpectError
    $reopened = Invoke-Tool 'get_screenshot' @{ id = $id; original = $true }
    Test-Preview $reopened 320 200
    Assert-Result ($reopened.structuredContent.screenshot.revision -eq $document.revision -and
        $reopened.structuredContent.screenshot.annotations.Count -eq 11) 'A preview or failed edit changed the screenshot.'
    Assert-Result ((Get-FileHash -LiteralPath $originalPath).Hash -eq $originalHash) 'The original screenshot changed.'

    $null = Invoke-Tool 'copy_screenshot' @{ id = $id }
    $png = Join-Path $testRoot 'Guide/01-save.png'
    $jpg = Join-Path $testRoot 'Guide/01-save.jpg'
    $result = Invoke-Tool 'export_screenshot' @{ id = $id; path = $png }
    Assert-Result ($result.structuredContent.width -eq 280 -and (Get-Item -LiteralPath $png).Length -gt 8) 'PNG export failed.'
    $null = Invoke-Tool 'export_screenshot' @{ id = $id; path = $png } -ExpectError
    $null = Invoke-Tool 'export_screenshot' @{ id = $id; path = $jpg }
    Assert-Result ([Convert]::ToHexString([IO.File]::ReadAllBytes($jpg)[0..2]) -eq 'FFD8FF') 'JPEG export failed.'
    $jpegHash = (Get-FileHash -LiteralPath $jpg).Hash
    $imported = Invoke-Tool 'import_image' @{ path = $jpg }
    Test-Preview $imported 280 170
    $importedId = $imported.structuredContent.screenshot.id
    Assert-Result ($importedId -ne $id -and (Invoke-Tool 'list_screenshots').structuredContent.screenshots[0].id -eq $importedId) 'The imported image is missing from the gallery.'
    $null = Invoke-Tool 'edit_screenshot' @{ id = $importedId; revision = $imported.structuredContent.screenshot.revision; operations = @($operations[1]); includePreview = $false }
    Assert-Result ((Get-FileHash -LiteralPath $jpg).Hash -eq $jpegHash) 'Editing the imported image changed the source file.'
    $null = Invoke-Tool 'open_editor' @{ id = $importedId }

    $child.StandardInput.Close()
    Assert-Result ($child.WaitForExit(10000)) 'The MCP server did not exit after stdin closed.'
    Assert-Result ($child.ExitCode -eq 0) "The MCP server exited with an error. $($stderr.GetAwaiter().GetResult())"
    Write-Output 'Verified MCP initialization, capture, image previews, all annotation kinds, edit conflicts, clipboard, export, import, and editor handoff.'
}
finally {
    if ($child) {
        if (-not $child.HasExited) { $child.Kill() }
        $child.Dispose()
    }
    if ($changedFolder) {
        if ($null -eq $previousPreferences) {
            Remove-ItemProperty -LiteralPath $settings -Name Preferences -ErrorAction SilentlyContinue
        }
        else {
            Set-ItemProperty -LiteralPath $settings -Name Preferences -Value $previousPreferences
        }
    }
    Remove-Item -LiteralPath $testRoot -Recurse -Force
}
