param([string]$SourceRoot=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
 & (Get-Process -Id $PID).Path -STA -NoProfile -File $PSCommandPath -SourceRoot $SourceRoot
 if($LASTEXITCODE -ne 0){throw 'Icon export failed'}
 return
}
Add-Type -AssemblyName PresentationCore,WindowsBase
$dimensions=16,20,24,32,40,48,64,128,256
foreach($variant in @('classic','quiet')){
 $svgPath=Join-Path $SourceRoot "design/tka/assets/logos/$variant/tka-DiskMap.svg"
 [xml]$svg=Get-Content -LiteralPath $svgPath -Raw
 $paths=@($svg.DocumentElement.ChildNodes | Where-Object LocalName -eq 'path')
 if($paths.Count -ne 2){throw 'Expected two filled paths in the DiskMap logo master'}
 $shapes=@(foreach($path in $paths){
  $brush=[Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($path.fill))
  @{Brush=$brush; Geometry=[Windows.Media.Geometry]::Parse($path.d)}
 })
 $pngs=@(foreach($size in $dimensions){
  $visual=[Windows.Media.DrawingVisual]::new()
  $drawing=$visual.RenderOpen()
  $drawing.PushTransform([Windows.Media.ScaleTransform]::new($size/256.0,$size/256.0))
  foreach($shape in $shapes){
   $drawing.DrawGeometry($shape.Brush,$null,$shape.Geometry)
  }
  $drawing.Pop()
  $drawing.Close()
  $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
  $bitmap.Render($visual)
  if($size -eq 16){
   $pixels=[byte[]]::new($size*$size*4)
   $bitmap.CopyPixels($pixels,$size*4,0)
   if($pixels[(8*16+8)*4+3] -ne 0 -or $pixels[3] -ne 0){throw 'The logo hub and corners must be transparent at 16 px'}
   $samples=@(@{X=2;Y=8},@{X=12;Y=4})
   for($i=0;$i -lt $samples.Count;$i++){
    $sample=$samples[$i]
    $offset=($sample.Y*16+$sample.X)*4
    $expected=$shapes[$i].Brush.Color
    if($pixels[$offset] -ne $expected.B -or $pixels[$offset+1] -ne $expected.G -or
       $pixels[$offset+2] -ne $expected.R -or $pixels[$offset+3] -ne 255){
     throw "The $variant logo must show both scheme colors at 16 px"
    }
   }
  }
  $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
  $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
  $frame=[IO.MemoryStream]::new()
  try {$encoder.Save($frame);,$frame.ToArray()} finally {$frame.Dispose()}
 })
 $stream=[IO.MemoryStream]::new()
 $writer=[IO.BinaryWriter]::new($stream)
 try {
  $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$dimensions.Count)
  $offset=6+16*$dimensions.Count
  for($i=0;$i -lt $dimensions.Count;$i++){
   $value=if($dimensions[$i] -eq 256){0}else{$dimensions[$i]}
   $writer.Write([byte]$value);$writer.Write([byte]$value);$writer.Write([byte]0);$writer.Write([byte]0)
   $writer.Write([uint16]1);$writer.Write([uint16]32)
   $writer.Write([uint32]$pngs[$i].Length);$writer.Write([uint32]$offset)
   $offset+=$pngs[$i].Length
  }
  foreach($png in $pngs){$writer.Write([byte[]]$png)}
  [IO.File]::WriteAllBytes((Join-Path $SourceRoot "Scanner/Assets/$variant.ico"),$stream.ToArray())
 }finally{$writer.Dispose()}
 Copy-Item -LiteralPath $svgPath -Destination (Join-Path $SourceRoot "Scanner/Assets/AppLogo-$variant.svg") -Force
}
Copy-Item -LiteralPath (Join-Path $SourceRoot 'Scanner/Assets/classic.ico') -Destination (Join-Path $SourceRoot 'Scanner/Scanner.ico') -Force
Copy-Item -LiteralPath (Join-Path $SourceRoot 'Scanner/Assets/AppLogo-classic.svg') -Destination (Join-Path $SourceRoot 'Scanner/Assets/AppLogo.svg') -Force
