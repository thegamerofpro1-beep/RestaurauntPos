#ifndef FixtureGuid
  #error FixtureGuid must identify this isolated test
#endif
#ifdef LegacyFixture
  #define FixtureVersion "1"
#else
  #define FixtureVersion "2"
#endif

[Setup]
AppId=CodexUpgradeFixture_{#FixtureGuid}
AppName=Codex isolated upgrade fixture
AppVersion={#FixtureVersion}
DefaultDirName={tmp}\CodexUpgradeFixture_{#FixtureGuid}
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
CreateAppDir=yes
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
OutputDir=..\..\output\installer-tests
OutputBaseFilename=InPlaceFixture{#FixtureVersion}

[Files]
Source: "..\..\output\installer-tests\payload{#FixtureVersion}.txt"; DestDir: "{app}"; DestName: "payload.txt"; Flags: ignoreversion
Source: "..\..\output\installer-tests\payload{#FixtureVersion}.txt"; DestDir: "{app}"; DestName: "RestaurantPOS14.exe"; Flags: ignoreversion

[Code]
const
  CurrentUninstallKey = 'CodexUpgradeFixture_{#FixtureGuid}_is1';
  LegacyUninstallKey = 'CodexUnusedLegacyFixture_{#FixtureGuid}_is1';

#include "..\..\installer\UpgradePolicy.iss"

#ifdef LegacyFixture
function InitializeUninstall: Boolean;
begin
  SaveStringToFile(ExpandConstant('{app}\unexpected-old-uninstall.txt'), 'Old uninstaller was executed', False);
  Result := False; { Simulates the reported broken old uninstaller. }
end;
#else
procedure CurStepChanged(CurStep: TSetupStep);
var
  Previous, FileName, Recovery: String;
begin
  if CurStep = ssInstall then
  begin
    if not RegQueryStringValue(HKCU,
      'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + CurrentUninstallKey,
      'InstallLocation', Previous) then RaiseException('Fixture v1 missing');
    #if defined(MissingUninstallerFixture) || defined(FontRetentionFixture)
      FileName := AddBackslash(Previous) + 'unins000.exe';
      #ifdef FontRetentionFixture
      if not CanRetainLegacyFont(CurrentUninstallKey, Previous) then
        RaiseException('Legacy font folder retention was rejected');
      #else
      if ResolveUninstallerFile(Previous, FileName) then RaiseException('Missing fixture uninstaller unexpectedly resolved');
      if not CanRetainMissingLegacy(CurrentUninstallKey, Previous, FileName, ExpandConstant('{app}')) then
        RaiseException('Verified different-folder retention was rejected');
      #endif
      Recovery := ExpandConstant('{src}\recovery-{#FixtureGuid}');
      if not ForceDirectories(Recovery) then RaiseException('Recovery folder failed');
      if not CopyFile(AddBackslash(Previous) + 'customer-preserved.txt', AddBackslash(Recovery) + 'customer-preserved.txt', False) then
        RaiseException('Recovery copy failed');
      Log('PASS: Legacy source files and recovery copy retained without uninstall.');
    #else
      if not IsInPlaceUpgrade(CurrentUninstallKey, Previous, '', ExpandConstant('{app}')) then
        RaiseException('In-place upgrade was incorrectly rejected');
      Log('PASS: Same-folder current product is updated without running its broken uninstaller.');
    #endif
  end;
end;
#endif
