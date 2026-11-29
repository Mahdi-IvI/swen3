# Android-App

Native Android client for the DMS backend. The app uses Kotlin and Jetpack Compose, and keeps the session token in memory only.

## Voraussetzungen

- JDK 21 (Gradle 8.11.1 does not support running on Java 25)
- Android SDK with Android 15 (API 35) and Build Tools installed
- Gradle 8.11.1 or newer compatible with Android Gradle Plugin 8.9.1

## Build and run

Start the backend from the repository root with `docker compose up --build -d`. This project does not include the Gradle wrapper yet. With JDK 21 and Gradle 8.11.1 installed, create the wrapper once from this folder using `gradle wrapper --gradle-version 8.11.1`. Then open this `android/` folder in Android Studio, allow Gradle sync, select the `app` run configuration and launch an emulator (API 26 or newer). The debug build defaults to `http://10.0.2.2:5176`, which reaches the host machine from the standard Android emulator. The debug manifest permits local HTTP only for development; release builds do not permit cleartext traffic.

To build from a terminal after creating the wrapper, run `./gradlew :app:assembleDebug` (or `./gradlew.bat :app:assembleDebug` in PowerShell). The APK is written to `app/build/outputs/apk/debug/app-debug.apk`.

For a physical device, change the API address in the login screen to the computer's LAN address, for example `http://192.168.1.20:5176`, and ensure the device can reach that address. Do not use the emulator address `10.0.2.2` on a physical phone. The current backend development setup uses HTTP; do not use this development configuration for production.

## Usage

Register or sign in with a DMS account. The document screen supports searching, opening nested folders, creating/editing/deleting folders, uploading supported files, editing document metadata, viewing details and deleting documents. Document details show the saved GenAI summary when the backend has one. The profile page displays the signed-in user's name. Uploads follow the backend limit of 15 MB and accept PDF, DOCX, XLSX, PPTX and TXT files.
