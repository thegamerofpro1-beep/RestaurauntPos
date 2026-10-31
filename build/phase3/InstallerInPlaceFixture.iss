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

[Code]
const
  CurrentUninstallKey = 'CodexUpgradeFixture_{#FixtureGuid}_is1';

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
  Previous: String;
begin
  if CurStep = ssInstall then
  begin
    if not RegQueryStringValue(HKCU,
      'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + CurrentUninstallKey,
      'InstallLocation', Previous) then RaiseException('Fixture v1 missing');
    if not IsInPlaceUpgrade(CurrentUninstallKey, Previous, '', ExpandConstant('{app}')) then
      RaiseException('In-place upgrade was incorrectly rejected');
    Log('PASS: Same-folder current product is updated without running its broken uninstaller.');
  end;
end;
#endif
