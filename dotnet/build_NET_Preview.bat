@echo off
setlocal EnableExtensions DisableDelayedExpansion

set "BUILD_MODE=both"
if defined FGS_BUILD_COMPACT set "BUILD_MODE=compact"
if /i "%~1"=="classic" set "BUILD_MODE=classic"
if /i "%~1"=="compact" set "BUILD_MODE=compact"
if /i "%~1"=="both" set "BUILD_MODE=both"
if "%~1"=="" goto :mode_ready
if /i "%~1"=="classic" goto :mode_ready
if /i "%~1"=="compact" goto :mode_ready
if /i "%~1"=="both" goto :mode_ready
echo Usage: build_NET_Preview.bat [both^|classic^|compact]
exit /b 2

:mode_ready
set "SCRIPT_DIR=%~dp0"
set "ROOT_DIR=%~dp0.."
set "SRC=%SCRIPT_DIR%FilmGrain_Studio_NET_Preview.cs"
set "STARTUPCORE=%SCRIPT_DIR%FilmGrain_NativeStartupCore.cs"
set "CORE=%SCRIPT_DIR%FilmGrain_BridgeExecutionCore.cs"
set "ENVCORE=%SCRIPT_DIR%FilmGrain_BridgeEnvironmentCore.cs"
set "HWCORE=%SCRIPT_DIR%FilmGrain_HardwareCapabilityCore.cs"
set "STATECORE=%SCRIPT_DIR%FilmGrain_BridgeStateCapture.cs"
set "TASKCORE=%SCRIPT_DIR%FilmGrain_BridgeTaskCoordinator.cs"
set "REQUESTCORE=%SCRIPT_DIR%FilmGrain_BridgeRequestPreparationCore.cs"
set "NATIVEX264=%SCRIPT_DIR%FilmGrain_NativeX264DigitalGrainCore.cs"
set "PIPECORE=%SCRIPT_DIR%FilmGrain_SharedPipeTimelineCore.cs"
set "HDRCORE=%SCRIPT_DIR%FilmGrain_SharedHdrPreprocessCore.cs"
set "NATIVEHEVC=%SCRIPT_DIR%FilmGrain_NativeHevcCore.cs"
set "NATIVEAV1=%SCRIPT_DIR%FilmGrain_NativeAv1Core.cs"
set "NATIVEAV1COPY=%SCRIPT_DIR%FilmGrain_NativeAv1GrainReplaceCore.cs"
set "NATIVESUB=%SCRIPT_DIR%FilmGrain_NativeSubtitlePrepareCore.cs"
set "MEDIACORE=%SCRIPT_DIR%FilmGrain_MediaProbeCore.cs"
set "MEDIASUMMARY=%SCRIPT_DIR%FilmGrain_MediaSummaryCore.cs"
set "WORKSPACECORE=%SCRIPT_DIR%FilmGrain_WorkspacePreflightCore.cs"
set "AV1INSPECTCORE=%SCRIPT_DIR%FilmGrain_Av1GrainInspectCore.cs"
set "SUBCORE=%SCRIPT_DIR%FilmGrain_SubtitleCore.cs"
set "SUBDIALOG=%SCRIPT_DIR%FilmGrain_SubtitleDialog.cs"
set "CONFIGUTILITY=%SCRIPT_DIR%FilmGrain_ConfigUtility.cs"
set "BITRATECORE=%SCRIPT_DIR%FilmGrain_BitrateRecommendationCore.cs"
set "INTERPOLATIONCORE=%SCRIPT_DIR%FilmGrain_InterpolationFrameRateCore.cs"
set "TABLECORE=%SCRIPT_DIR%FilmGrain_Av1GrainTableSelectionCore.cs"
set "CATALOGCORE=%SCRIPT_DIR%FilmGrain_GrainFileCatalogCore.cs"
set "LUTCATALOG=%SCRIPT_DIR%FilmGrain_LutCatalogCore.cs"
set "FILMLUTCORE=%SCRIPT_DIR%FilmGrain_FilmLutCore.cs"
set "COLORFORM=%SCRIPT_DIR%FilmGrain_NativeColorCorrectionForm.cs"
set "LANGCORE=%SCRIPT_DIR%FilmGrain_LanguagePack.cs"
set "CONFIGCORE=%SCRIPT_DIR%FilmGrain_ConfigCore.cs"
set "SETTINGSDIALOGS=%SCRIPT_DIR%FilmGrain_SettingsDialogs.cs"
set "NETWORKPROXY=%SCRIPT_DIR%FilmGrain_NetworkProxyCore.cs"
set "FGSIMTEXTURE=%SCRIPT_DIR%FilmGrain_FgsimTextureCore.cs"
set "OUT_DIR=%SCRIPT_DIR%build"
set "ICON=%ROOT_DIR%\Utils\FGS.ico"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if exist "%CSC%" goto :compiler_found
set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if exist "%CSC%" goto :compiler_found

echo [ERROR] .NET Framework C# compiler was not found.
echo Expected: %%WINDIR%%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
echo           %%WINDIR%%\Microsoft.NET\Framework\v4.0.30319\csc.exe
exit /b 1

:compiler_found
rem Framework csc.exe does not search the .NET 4.8 targeting-pack folder for WPF references.
set "WPF_REF_DIR=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if not exist "%WPF_REF_DIR%\PresentationCore.dll" goto :missing_wpf_refs
if not exist "%WPF_REF_DIR%\PresentationFramework.dll" goto :missing_wpf_refs
if not exist "%WPF_REF_DIR%\WindowsBase.dll" goto :missing_wpf_refs
if not exist "%WPF_REF_DIR%\WindowsFormsIntegration.dll" goto :missing_wpf_refs
if not exist "%STARTUPCORE%" exit /b 1
if not exist "%SRC%" goto :missing_source
if not exist "%CORE%" goto :missing_core
if not exist "%ENVCORE%" goto :missing_envcore
if not exist "%HWCORE%" goto :missing_hwcore
if not exist "%STATECORE%" goto :missing_statecore
if not exist "%TASKCORE%" goto :missing_taskcore
if not exist "%REQUESTCORE%" goto :missing_requestcore
if not exist "%NATIVEX264%" exit /b 1
if not exist "%PIPECORE%" exit /b 1
if not exist "%HDRCORE%" exit /b 1
if not exist "%NATIVEHEVC%" exit /b 1
if not exist "%NATIVEAV1%" exit /b 1
if not exist "%NATIVEAV1COPY%" exit /b 1
if not exist "%NATIVESUB%" exit /b 1
if not exist "%MEDIACORE%" goto :missing_mediacore
if not exist "%MEDIASUMMARY%" exit /b 1
if not exist "%WORKSPACECORE%" exit /b 1
if not exist "%AV1INSPECTCORE%" goto :missing_av1inspectcore
if not exist "%SUBCORE%" exit /b 1
if not exist "%SUBDIALOG%" exit /b 1
if not exist "%CONFIGUTILITY%" exit /b 1
if not exist "%BITRATECORE%" exit /b 1
if not exist "%INTERPOLATIONCORE%" exit /b 1
if not exist "%TABLECORE%" exit /b 1
if not exist "%CATALOGCORE%" exit /b 1
if not exist "%LUTCATALOG%" exit /b 1
if not exist "%FILMLUTCORE%" exit /b 1
if not exist "%COLORFORM%" exit /b 1
if not exist "%LANGCORE%" exit /b 1
if not exist "%CONFIGCORE%" exit /b 1
if not exist "%SETTINGSDIALOGS%" exit /b 1
if not exist "%NETWORKPROXY%" exit /b 1
if not exist "%FGSIMTEXTURE%" exit /b 1
rem Restore exactly the source-controlled Dark film cache for a fresh Git checkout.
if exist "%ROOT_DIR%\Utils\_FilmBorders\cinema35_dark_1920x1080_rgba.raw.gz" (
    powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%SCRIPT_DIR%BuildTools\Restore_FilmBorderDarkAssets.ps1" -Root "%ROOT_DIR%"
    if errorlevel 1 exit /b 1
)
if not exist "%~dp0FilmGrain_SetupPhase1.cs" exit /b 1
if not exist "%~dp0FilmGrain_QueueHistory.cs" exit /b 1
if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"
if errorlevel 1 goto :mkdir_failed

if /i "%BUILD_MODE%"=="compact" goto :compact_only
call :build_edition classic
if errorlevel 1 exit /b 1
if /i "%BUILD_MODE%"=="classic" exit /b 0

:compact_only
call :build_edition compact
if errorlevel 1 exit /b 1
exit /b 0

:build_edition
set "OUT_EXE=%OUT_DIR%\FilmGrain_Studio_NET_Preview.exe"
set "ROOT_EXE=%ROOT_DIR%\FilmGrain_Studio.exe"
set "UI_DEFINE="
if /i "%~1"=="compact" (
    set "OUT_EXE=%OUT_DIR%\FilmGrain_Studio_Compact.exe"
    set "ROOT_EXE=%ROOT_DIR%\FilmGrain_Studio_Compact.exe"
    set "UI_DEFINE=/define:FGS_COMPACT"
)

echo ============================================================
echo Film Grain Studio .NET Preview Build (%~1)
echo ============================================================
echo Compiler: "%CSC%"
echo Source  : "%SRC%"
echo Core    : "%CORE%"
echo EnvCore : "%ENVCORE%"
echo HwCore  : "%HWCORE%"
echo State   : "%STATECORE%"
echo Task    : "%TASKCORE%"
echo Request : "%REQUESTCORE%"
echo Media   : "%MEDIACORE%"
echo AV1 Ins : "%AV1INSPECTCORE%"
echo Proxy   : "%NETWORKPROXY%"
echo Output  : "%OUT_EXE%"
echo.

if exist "%ICON%" goto :build_with_icon
goto :build_without_icon

:build_with_icon
"%CSC%" /nologo %UI_DEFINE% /target:winexe /platform:anycpu /optimize+ /utf8output /out:"%OUT_EXE%" /win32icon:"%ICON%" /lib:"%WPF_REF_DIR%" /reference:System.dll /reference:System.Core.dll /reference:System.Numerics.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:PresentationCore.dll /reference:PresentationFramework.dll /reference:WindowsBase.dll /reference:WindowsFormsIntegration.dll /reference:System.Xaml.dll "%SRC%" "%STARTUPCORE%" "%CORE%" "%ENVCORE%" "%HWCORE%" "%SCRIPT_DIR%FilmGrain_PresetCore.cs" "%SCRIPT_DIR%FilmGrain_PresetUI.cs" "%STATECORE%" "%TASKCORE%" "%REQUESTCORE%" "%NATIVEX264%" "%NATIVEHEVC%" "%HDRCORE%" "%~dp0FilmGrain_Preprocessing.cs" "%~dp0FilmGrain_QueueHistory.cs" "%PIPECORE%" "%NATIVEAV1%" "%NATIVEAV1COPY%" "%~dp0FilmGrain_NativeGrainPreviewForm.cs" "%~dp0FilmGrain_GpuAdvancedPreview.cs" "%~dp0FilmGrain_FilmBorderCatalog.cs" "%~dp0FilmGrain_FilmBorderMotionCore.cs" "%~dp0FilmGrain_FilmBorderExpandCanvasCore.cs" "%NATIVESUB%" "%MEDIACORE%" "%MEDIASUMMARY%" "%WORKSPACECORE%" "%AV1INSPECTCORE%" "%SUBCORE%" "%SUBDIALOG%" "%CONFIGUTILITY%" "%BITRATECORE%" "%INTERPOLATIONCORE%" "%TABLECORE%" "%SCRIPT_DIR%GrainWorkshop\GrainTable.cs" "%SCRIPT_DIR%GrainWorkshop\GrainReferenceVerifier.cs" "%SCRIPT_DIR%FilmGrain_GrainWorkshopCore.cs" "%SCRIPT_DIR%FilmGrain_GrainWorkshopSvtCore.cs" "%SCRIPT_DIR%FilmGrain_GrainWorkshopForm.cs" "%CATALOGCORE%" "%LUTCATALOG%" "%FILMLUTCORE%" "%~dp0FilmGrain_ColorGradeCore.cs" "%~dp0FilmGrain_NativeColorGradeUI.cs" "%COLORFORM%" "%~dp0FilmGrain_OutputPreview.cs" "%LANGCORE%" "%CONFIGCORE%" "%SETTINGSDIALOGS%" "%~dp0FilmGrain_TrueHdrCore.cs" "%~dp0FilmGrain_TrueHdrPreviewFrames.cs" "%~dp0FilmGrain_TrueHdrWindow.cs" "%~dp0FilmGrain_Theme.cs" "%~dp0FilmGrain_ResourceMonitor.cs" "%NETWORKPROXY%" "%FGSIMTEXTURE%" "%~dp0FilmGrain_SetupPhase1.cs" "%~dp0FilmGrain_NativeLibraryTools.cs" "%~dp0FilmGrain_NativeLutRecords.cs" "%~dp0FilmGrain_NativeLutGalleryForm.cs" "%~dp0FilmGrain_NativeArchiveCore.cs" "%~dp0FilmGrain_NativeSetupCore.cs"
goto :build_done

:build_without_icon
"%CSC%" /nologo %UI_DEFINE% /target:winexe /platform:anycpu /optimize+ /utf8output /out:"%OUT_EXE%" /lib:"%WPF_REF_DIR%" /reference:System.dll /reference:System.Core.dll /reference:System.Numerics.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:PresentationCore.dll /reference:PresentationFramework.dll /reference:WindowsBase.dll /reference:WindowsFormsIntegration.dll /reference:System.Xaml.dll "%SRC%" "%STARTUPCORE%" "%CORE%" "%ENVCORE%" "%HWCORE%" "%SCRIPT_DIR%FilmGrain_PresetCore.cs" "%SCRIPT_DIR%FilmGrain_PresetUI.cs" "%STATECORE%" "%TASKCORE%" "%REQUESTCORE%" "%NATIVEX264%" "%NATIVEHEVC%" "%HDRCORE%" "%~dp0FilmGrain_Preprocessing.cs" "%~dp0FilmGrain_QueueHistory.cs" "%PIPECORE%" "%NATIVEAV1%" "%NATIVEAV1COPY%" "%~dp0FilmGrain_NativeGrainPreviewForm.cs" "%~dp0FilmGrain_GpuAdvancedPreview.cs" "%~dp0FilmGrain_FilmBorderCatalog.cs" "%~dp0FilmGrain_FilmBorderMotionCore.cs" "%~dp0FilmGrain_FilmBorderExpandCanvasCore.cs" "%NATIVESUB%" "%MEDIACORE%" "%MEDIASUMMARY%" "%WORKSPACECORE%" "%AV1INSPECTCORE%" "%SUBCORE%" "%SUBDIALOG%" "%CONFIGUTILITY%" "%BITRATECORE%" "%INTERPOLATIONCORE%" "%TABLECORE%" "%SCRIPT_DIR%GrainWorkshop\GrainTable.cs" "%SCRIPT_DIR%GrainWorkshop\GrainReferenceVerifier.cs" "%SCRIPT_DIR%FilmGrain_GrainWorkshopCore.cs" "%SCRIPT_DIR%FilmGrain_GrainWorkshopSvtCore.cs" "%SCRIPT_DIR%FilmGrain_GrainWorkshopForm.cs" "%CATALOGCORE%" "%LUTCATALOG%" "%FILMLUTCORE%" "%~dp0FilmGrain_ColorGradeCore.cs" "%~dp0FilmGrain_NativeColorGradeUI.cs" "%COLORFORM%" "%~dp0FilmGrain_OutputPreview.cs" "%LANGCORE%" "%CONFIGCORE%" "%SETTINGSDIALOGS%" "%~dp0FilmGrain_TrueHdrCore.cs" "%~dp0FilmGrain_TrueHdrPreviewFrames.cs" "%~dp0FilmGrain_TrueHdrWindow.cs" "%~dp0FilmGrain_Theme.cs" "%~dp0FilmGrain_ResourceMonitor.cs" "%NETWORKPROXY%" "%FGSIMTEXTURE%" "%~dp0FilmGrain_SetupPhase1.cs" "%~dp0FilmGrain_NativeLibraryTools.cs" "%~dp0FilmGrain_NativeLutRecords.cs" "%~dp0FilmGrain_NativeLutGalleryForm.cs" "%~dp0FilmGrain_NativeArchiveCore.cs" "%~dp0FilmGrain_NativeSetupCore.cs"

:build_done
if errorlevel 1 goto :compile_failed

rem Verify the actual compiled artifact against physical Windows Framework APIs.
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%SCRIPT_DIR%BuildTools\Test_Framework_Api.ps1" -Executable "%OUT_EXE%"
if errorlevel 1 goto :compile_failed

echo.
copy /b /y "%OUT_EXE%" "%ROOT_EXE%" >nul
if errorlevel 1 goto :publish_failed
echo [OK] Build completed.
echo "%ROOT_EXE%"
echo "%OUT_EXE%"
exit /b 0

:missing_wpf_refs
echo [ERROR] .NET Framework 4.8 WPF reference assemblies are missing.
echo Expected WPF references in: "%WPF_REF_DIR%"
exit /b 1

:missing_source
echo [ERROR] Source file not found:
echo "%SRC%"
exit /b 1

:missing_core
echo [ERROR] Core source file not found:
echo "%CORE%"
exit /b 1

:missing_envcore
echo [ERROR] Environment core source file not found:
echo "%ENVCORE%"
exit /b 1

:missing_hwcore
echo [ERROR] Hardware capability core source file not found:
echo "%HWCORE%"
exit /b 1

:missing_statecore
echo [ERROR] Bridge state-capture source file not found:
echo "%STATECORE%"
exit /b 1

:missing_taskcore
echo [ERROR] Bridge task coordinator source file not found:
echo "%TASKCORE%"
exit /b 1

:missing_requestcore
echo [ERROR] Bridge request-preparation source file not found:
echo "%REQUESTCORE%"
exit /b 1

:missing_mediacore
echo [ERROR] Media probe core source file not found:
echo "%MEDIACORE%"
exit /b 1

:missing_av1inspectcore
echo [ERROR] AV1 grain inspect core source file not found:
echo "%AV1INSPECTCORE%"
exit /b 1

:mkdir_failed
echo [ERROR] Failed to create output directory:
echo "%OUT_DIR%"
exit /b 1

:compile_failed
echo.
echo [ERROR] Build failed.
exit /b 1

:publish_failed
echo [ERROR] Could not update the root .NET EXE. Close Film Grain Studio and retry.
exit /b 1
