Remove-Item -Path build\Translator\*.pdb -Force -ErrorAction SilentlyContinue

Compress-Archive -Path build\Translator -DestinationPath "build\Translator_${env:VERSION}.${env:RUNTIME}.zip" -Force
