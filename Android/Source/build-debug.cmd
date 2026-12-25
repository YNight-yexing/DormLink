@echo off
setlocal
cd /d "%~dp0"
if not defined ANDROID_HOME (
  echo ANDROID_HOME is not set. Point it to an Android SDK containing Platform 35 and Build Tools 35.0.0.
  exit /b 1
)
if not defined JAVA_HOME (
  echo JAVA_HOME is not set. Point it to a JDK 21 installation.
  exit /b 1
)
set "SDK_TOOLS=%ANDROID_HOME%\build-tools\35.0.0"
set "ANDROID_JAR=%ANDROID_HOME%\platforms\android-35\android.jar"
set "APK_OUT=build\standalone"
if not exist "%APK_OUT%\classes" mkdir "%APK_OUT%\classes"
if not exist "%APK_OUT%\dex" mkdir "%APK_OUT%\dex"
"%SDK_TOOLS%\aapt2.exe" compile --dir app\src\main\res -o "%APK_OUT%\resources.zip" || exit /b 1
powershell.exe -NoProfile -Command "$m=[xml][IO.File]::ReadAllText('app/src/main/AndroidManifest.xml'); $m.DocumentElement.SetAttribute('package','cn.dormlink.mobile'); $m.Save('build/standalone/AndroidManifest.xml')" || exit /b 1
"%SDK_TOOLS%\aapt2.exe" link -I "%ANDROID_JAR%" -o "%APK_OUT%\unsigned.apk" --manifest "%APK_OUT%\AndroidManifest.xml" --min-sdk-version 29 --target-sdk-version 34 --version-code 1 --version-name 0.1.0 -A app\src\main\assets "%APK_OUT%\resources.zip" || exit /b 1
"%JAVA_HOME%\bin\javac.exe" --release 8 -encoding UTF-8 -classpath "%ANDROID_JAR%" -d "%APK_OUT%\classes" app\src\main\java\cn\dormlink\mobile\*.java || exit /b 1
"%JAVA_HOME%\bin\jar.exe" cf "%APK_OUT%\classes.jar" -C "%APK_OUT%\classes" . || exit /b 1
call "%SDK_TOOLS%\d8.bat" --min-api 29 --lib "%ANDROID_JAR%" --output "%APK_OUT%\dex" "%APK_OUT%\classes.jar" || exit /b 1
"%JAVA_HOME%\bin\jar.exe" uf "%APK_OUT%\unsigned.apk" -C "%APK_OUT%\dex" classes.dex || exit /b 1
"%SDK_TOOLS%\zipalign.exe" -f 4 "%APK_OUT%\unsigned.apk" "%APK_OUT%\aligned.apk" || exit /b 1
if not exist "%APK_OUT%\debug.keystore" "%JAVA_HOME%\bin\keytool.exe" -genkeypair -keystore "%APK_OUT%\debug.keystore" -storepass android -keypass android -alias androiddebugkey -keyalg RSA -keysize 2048 -validity 3650 -dname "CN=DormLink Debug" || exit /b 1
call "%SDK_TOOLS%\apksigner.bat" sign --ks "%APK_OUT%\debug.keystore" --ks-pass pass:android --out "%APK_OUT%\DormLink-Android-debug.apk" "%APK_OUT%\aligned.apk" || exit /b 1
call "%SDK_TOOLS%\apksigner.bat" verify "%APK_OUT%\DormLink-Android-debug.apk" || exit /b 1
echo APK: %APK_OUT%\DormLink-Android-debug.apk
