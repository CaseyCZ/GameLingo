$ErrorActionPreference = 'Stop'
$revision = '65727574dfcd264acbb0c3e07860e4e9e9b22185'
$models = @{
  'eng.traineddata' = 'bbef4675053b5b468cdb477053e28b1c698ba08e'
  'deu.traineddata' = '97ed7b2b60f2771c07040660ef0f6daf596dc7bf'
  'fra.traineddata' = 'd9e2b2160be0d1ca3b8f1bf2730fae476ef3b4a6'
  'spa.traineddata' = '72e901f13ca52cfe34cf239a368b9ed3c0ddaf26'
  'ita.traineddata' = 'edbffbe0e51892b240630b5eeabededa7e7c9c4f'
  'por.traineddata' = 'e9f373e95c66b4bf557c263721ef31f78e5bc301'
  'LICENSE' = 'd645695673349e3947e8e5ae42332d0ac3164cd7'
}
$destination = Join-Path $PSScriptRoot 'GameLingo.Windows/tessdata'
New-Item -ItemType Directory -Force $destination | Out-Null
foreach ($name in $models.Keys) {
  $file = Join-Path $destination $name
  Invoke-WebRequest -Uri "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/$revision/$name" -OutFile $file
  $actual = (& git hash-object --no-filters -- $file).Trim()
  if ($LASTEXITCODE -ne 0 -or $actual -ne $models[$name]) { throw "OCR model or license mismatch: $name" }
}
