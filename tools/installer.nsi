Unicode true
RequestExecutionLevel user
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"
!ifdef TEST_BUILD
  !define NAME "拾义 QA"
  !define ID "Shiyi.Desktop.QA"
  InstallDir "$LOCALAPPDATA\Programs\ShiyiQA"
!else
  !define NAME "拾义"
  !define ID "Shiyi.Desktop"
  InstallDir "$LOCALAPPDATA\Programs\Shiyi"
!endif
!define REG "Software\Microsoft\Windows\CurrentVersion\Uninstall\${ID}"
Name "${NAME}"
OutFile "${OUTPUT}"
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "${NAME} Windows 客户端"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "LegalCopyright" "Shiyi · Apache 2.0"
!define MUI_ICON "${LOGO}"
!define MUI_UNICON "${LOGO}"
!define MUI_WELCOMEPAGE_TEXT "在当前 Windows 账户下安装拾义。$\r$\n$\r$\n请先从托盘退出旧版本。已有的阅读记录、收藏和设置会保留。"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\拾义.exe"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Var staging
Function .onInit
 SetShellVarContext current
 SetRegView 64
 ${GetParameters} $0
 ClearErrors
 ${GetOptions} $0 "/STAGEONLY" $1
 ${IfNot} ${Errors}
    StrCpy $staging "yes"
 ${EndIf}
 ClearErrors
FunctionEnd

Section
 SetOutPath "$INSTDIR"
 IfFileExists "$INSTDIR\拾义.exe" 0 fresh
 IfFileExists "$INSTDIR\installed.flag" fresh
 Abort "目标目录中已有便携版，不能覆盖安装。"
 fresh:
 SetOverwrite on
 File /r "${PROGRAM}\*.*"
 FileOpen $0 "$INSTDIR\installed.flag" w
 FileWrite $0 "${ID}"
 FileClose $0
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 IfErrors fail
 StrCmp $staging "yes" done
 WriteRegStr HKCU "${REG}" "DisplayName" "${NAME}"
 WriteRegStr HKCU "${REG}" "DisplayVersion" "${VERSION}"
 WriteRegStr HKCU "${REG}" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "${REG}" "DisplayIcon" "$INSTDIR\拾义.exe"
 WriteRegStr HKCU "${REG}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 WriteRegStr HKCU "${REG}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
 WriteRegDWORD HKCU "${REG}" "NoModify" 1
 WriteRegDWORD HKCU "${REG}" "NoRepair" 1
 CreateShortCut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\拾义.exe"
 IfErrors fail done
 fail:
 SetErrorLevel 2
 Abort "无法完成安装，请检查目录权限和文件占用。"
 done:
SectionEnd

Section "Uninstall"
 SetShellVarContext current
 SetRegView 64
 ReadRegStr $0 HKCU "${REG}" "InstallLocation"
 StrCmp $0 "$INSTDIR" 0 refused
 IfFileExists "$INSTDIR\installed.flag" 0 refused
 ClearErrors
 Delete "$INSTDIR\拾义.exe"
 IfErrors refused
 ReadRegStr $1 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "${ID}"
 StrCmp $1 '"$INSTDIR\拾义.exe" --background' 0 +2
 DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "${ID}"
 Delete "$SMPROGRAMS\${NAME}.lnk"
 DeleteRegKey HKCU "${REG}"
 !include "${CLEANUP}"
 Delete "$INSTDIR\installed.flag"
 Delete "$INSTDIR\Uninstall.exe"
 SetOutPath "$TEMP"
 RMDir "$INSTDIR"
 Goto done
 refused:
 SetErrorLevel 2
 Abort "拾义仍在运行，或安装目录与登记位置不同。"
 done:
SectionEnd
