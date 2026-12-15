param(
 [switch]$Build,
 [ValidateSet('McpProject','LiveCamera','ExternalDevice','ManualClip','RecordingCard','MotionStability','Effects','ExportCorrectness','UpdateIntegrity','MacProjectAudio','MacProjectExport','MacProjectOpening','MacProjectRelocation','MacInsertedOpening','MacInsertedFraming','MacFlatHtml','MacVideoTransferAspect','MacMcpMediaDecoration','MacMcpMediaAspect','MacMcpInsertCrop','MacHtmlViewport','MacMcpHtmlViewport','MacMotionSummary','MotionEditIsolation','MacMotionTransform','MacMotionElementPath','MacMotionPaint','MacMotionBackgroundImage','MotionElementMeasure','MotionElementCanvas','MainMotionElementCanvas','MotionElementDrag','MainMotionElementDrag','MotionElementKeys','MotionElementPick','MotionElementMulti','MotionElementMarquee','MotionElementText','MotionElementShape','MotionElementQuickText','MotionElementImage','MotionElementBackground','TimelineAttributes','MacMcpHtmlElements','MacFramedHtmlCrop','MacVideoFrameFlag','MacFlatVideo','MacVideoSound','MacMissingVideoSound','MacMissingHtmlSound','MacInsertedEffectScope','MacFramedVideoAspect','MacInsertedDecoration','MacBorderOpacity','MacFlatDefaults','MacInsertedStillCrop','MacExportLimit','VisualSnapshot')]
 [string[]]$Cases=@('McpProject')
)
$ErrorActionPreference='Stop'
$bin=Join-Path $PSScriptRoot 'bin'
$app=Join-Path $bin 'DogSC.Windows.exe'
$mcp=Join-Path $bin 'DogSC.Mcp.exe'
$manifest=Join-Path $bin 'verification-manifest.json'
$entries=@{
 McpProject=@('--mcp-project-test','mcp-project-results.txt')
 ManualClip=@('--mcp-manual-clip-smoke','mcp-manual-clip-smoke-results.txt')
 RecordingCard=@('--mcp-recording-card-smoke','mcp-recording-card-smoke-results.txt')
 MotionStability=@('--motion-stability-test','motion-stability-results.txt')
 Effects=@('--effects-test','effects-results.txt')
 ExportCorrectness=@('--export-correctness-test','export-correctness-results.txt')
 UpdateIntegrity=@('--update-test','update-results.txt')
 MacProjectAudio=@('--mac-project-audio-test','mac-project-audio-results.txt')
 MacProjectExport=@('--mac-project-export-test','mac-project-export-results.txt')
 MacProjectOpening=@('--mac-project-opening-test','mac-project-opening-results.txt')
 MacProjectRelocation=@('--mac-project-relocation-test','mac-project-relocation-results.txt')
 MacInsertedOpening=@('--mac-inserted-opening-test','mac-inserted-opening-results.txt')
 MacInsertedFraming=@('--mac-inserted-framing-test','mac-inserted-framing-results.txt')
 MacFlatHtml=@('--mac-flat-html-test','mac-flat-html-results.txt')
 MacVideoTransferAspect=@('--mac-video-transfer-aspect-test','mac-video-transfer-aspect-results.txt')
 MacMcpMediaDecoration=@('--mac-mcp-media-decoration-test','mac-mcp-media-decoration-results.txt')
 MacMcpMediaAspect=@('--mac-mcp-media-aspect-test','mac-mcp-media-aspect-results.txt')
 MacMcpInsertCrop=@('--mac-mcp-insert-crop-test','mac-mcp-insert-crop-results.txt')
 MacHtmlViewport=@('--mac-html-viewport-test','mac-html-viewport-results.txt')
 MacMcpHtmlViewport=@('--mac-mcp-html-viewport-test','mac-mcp-html-viewport-results.txt')
 MacMotionSummary=@('--mac-motion-summary-test','mac-motion-summary-results.txt')
 MotionEditIsolation=@('--motion-edit-isolation-test','motion-edit-isolation-results.txt')
 MacMotionTransform=@('--mac-motion-transform-test','mac-motion-transform-results.txt')
 MacMotionElementPath=@('--mac-motion-element-path-test','mac-motion-element-path-results.txt')
 MacMotionPaint=@('--mac-motion-paint-test','mac-motion-paint-results.txt')
 MacMotionBackgroundImage=@('--mac-motion-background-image-test','mac-motion-background-image-results.txt')
 MotionElementMeasure=@('--motion-element-measure-test','motion-element-measure-results.txt')
 TimelineAttributes=@('--timeline-attributes-test','timeline-attributes-results.txt')
 MotionElementBackground=@('--motion-element-background-test','motion-element-background-results.txt')
 MotionElementImage=@('--motion-element-image-test','motion-element-image-results.txt')
 MotionElementQuickText=@('--motion-element-quick-text-test','motion-element-quick-text-results.txt')
 MotionElementShape=@('--motion-element-shape-test','motion-element-shape-results.txt')
 MotionElementText=@('--motion-element-text-test','motion-element-text-results.txt')
 MotionElementMarquee=@('--motion-element-marquee-test','motion-element-marquee-results.txt')
 MotionElementMulti=@('--motion-element-multi-test','motion-element-multi-results.txt')
 MotionElementPick=@('--motion-element-pick-test','motion-element-pick-results.txt')
 MotionElementKeys=@('--motion-element-keys-test','motion-element-keys-results.txt')
 MainMotionElementDrag=@('--main-motion-element-drag-test','main-motion-element-drag-results.txt')
 MotionElementDrag=@('--motion-element-drag-test','motion-element-drag-results.txt')
 MainMotionElementCanvas=@('--main-motion-element-canvas-test','main-motion-element-canvas-results.txt')
 MotionElementCanvas=@('--motion-element-canvas-test','motion-element-canvas-results.txt')
 MacMcpHtmlElements=@('--mac-mcp-html-elements-test','mac-mcp-html-elements-results.txt')
 MacFramedHtmlCrop=@('--mac-framed-html-crop-test','mac-framed-html-crop-results.txt')
 MacVideoFrameFlag=@('--mac-video-frame-flag-test','mac-video-frame-flag-results.txt')
 MacFlatVideo=@('--mac-flat-video-test','mac-flat-video-results.txt')
 MacVideoSound=@('--mac-video-sound-test','mac-video-sound-results.txt')
 MacMissingVideoSound=@('--mac-missing-video-sound-test','mac-missing-video-sound-results.txt')
 MacMissingHtmlSound=@('--mac-missing-html-sound-test','mac-missing-html-sound-results.txt')
 MacInsertedEffectScope=@('--mac-inserted-effect-scope-test','mac-inserted-effect-scope-results.txt')
 MacFramedVideoAspect=@('--mac-framed-video-aspect-test','mac-framed-video-aspect-results.txt')
 MacInsertedDecoration=@('--mac-inserted-decoration-test','mac-inserted-decoration-results.txt')
 MacBorderOpacity=@('--mac-border-opacity-test','mac-border-opacity-results.txt')
 MacFlatDefaults=@('--mac-flat-defaults-test','mac-flat-defaults-results.txt')
 MacInsertedStillCrop=@('--mac-inserted-still-crop-test','mac-inserted-still-crop-results.txt')
 MacExportLimit=@('--mac-export-limit-test','mac-export-limit-results.txt')
 VisualSnapshot=@('--visual-test --snapshot-only','visual-results.txt')
 LiveCamera=@('--camera-live-preview-test','camera-live-preview-results.txt')
 ExternalDevice=@('--external-device-recording-test','external-device-recording-results.txt')
}
function Get-ExecutableHash([string]$Path){
 if(Test-Path -LiteralPath $Path -PathType Leaf){return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash}
 return $null
}
function Write-VerificationManifest($entry){
 $checks=@()
 if(Test-Path -LiteralPath $manifest -PathType Leaf){
  try{$previous=Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json; $checks=@($previous.checks | Where-Object { $_ })}
  catch{Write-Warning 'The old verification manifest could not be read; starting a new list.'}
 }
 $checks=@($checks+$entry | Select-Object -Last 40)
 $temp=Join-Path $bin ('verification-manifest-'+[Guid]::NewGuid().ToString('N')+'.tmp')
 try{
  [ordered]@{schemaVersion=1;checks=$checks} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $temp -Encoding UTF8
  Move-Item -LiteralPath $temp -Destination $manifest -Force
 }finally{if(Test-Path -LiteralPath $temp -PathType Leaf){Remove-Item -LiteralPath $temp -Force}}
}
if(Get-Process DogSC.Windows -ErrorAction SilentlyContinue){throw 'Close the running DogSC window or wait for its test before proceeding.'}
if($Build){& (Join-Path $PSScriptRoot 'build.ps1')}
if(-not (Test-Path -LiteralPath $app -PathType Leaf)){throw 'Build DogSC.Windows.exe first, or pass -Build.'}
foreach($case in $Cases){
 if(Get-Process DogSC.Windows -ErrorAction SilentlyContinue){throw 'A DogSC instance is already active.'}
 $flag,$leaf=$entries[$case]
 $report=Join-Path $bin $leaf
 $before=if(Test-Path -LiteralPath $report){(Get-Item -LiteralPath $report).LastWriteTimeUtc}else{[DateTime]::MinValue}
 $appHash=Get-ExecutableHash $app
 $mcpHash=Get-ExecutableHash $mcp
 $child=Start-Process -FilePath $app -ArgumentList $flag -WindowStyle Hidden -PassThru -Wait
 if(-not (Test-Path -LiteralPath $report)){throw "$case did not produce a report (exit $($child.ExitCode))."}
 $written=Get-Item -LiteralPath $report
 $lines=@(Get-Content -LiteralPath $report)
 Write-Output "$case [$($written.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))]"
 Write-Output $lines
 if($written.LastWriteTimeUtc -le $before -or $child.ExitCode -ne 0 -or $lines[0] -notlike 'PASS:*'){
  throw "$case did not produce a fresh passing report (exit $($child.ExitCode))."
 }
 if($appHash -ne (Get-ExecutableHash $app) -or $mcpHash -ne (Get-ExecutableHash $mcp)){
  throw "A DogSC executable changed during $case. Do not use this report for the newer build."
 }
 Write-VerificationManifest ([ordered]@{case=$case;verifiedAtUtc=$written.LastWriteTimeUtc.ToString('o');report=$leaf;
  appSha256=$appHash;mcpSha256=$mcpHash;reportSha256=(Get-ExecutableHash $report);summary=[string]$lines[0]})
}

