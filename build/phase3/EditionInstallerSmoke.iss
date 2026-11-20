#ifndef Edition
  #define Edition "Standard"
#endif
[Setup]
AppId=CodexEditionInstallerPolicySmoke
AppName=Edition installer policy smoke
AppVersion=1
DefaultDirName={tmp}\CodexEditionInstallerPolicySmoke
PrivilegesRequired=lowest
Uninstallable=no
CreateUninstallRegKey=no
OutputDir=..\..\output\installer-tests
OutputBaseFilename=EditionInstallerSmoke_{#Edition}
[Code]
const
#if Edition == "Online"
  CurrentUninstallKey = '{2D3B9454-85F0-4DCA-8F19-8473F05E4CBA}_is1';
  OtherUninstallKey = '{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}_is1';
#else
  CurrentUninstallKey = '{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}_is1';
  OtherUninstallKey = '{2D3B9454-85F0-4DCA-8F19-8473F05E4CBA}_is1';
#endif
  LegacyUninstallKey = '{CF8D9C8A-8B39-4F0E-9F0D-9E0D1A23C2B4}}_is1';
#include "..\..\installer\UpgradePolicy.iss"
#include "..\..\installer\EditionPolicy.iss"
var Checks: Integer;
procedure Check(Condition: Boolean);
begin
  Checks := Checks + 1;
  if not Condition then RaiseException('Edition policy assertion ' + IntToStr(Checks) + ' failed');
end;
function InitializeSetup: Boolean;
var A, B, Report: String;
begin
  { This fixture exits before installing, registry changes or uninstalling. }
  Result := False;
  Report := ExpandConstant('{srcexe}') + '.result.txt';
  try
    A := 'C:\Program Files (x86)\Hitech Computers\RestaurantPOS14';
    B := A + ' Online';
    Check(not EditionDirectoriesOverlap(A, B));
    Check(EditionDirectoriesOverlap(A, A));
    Check(EditionDirectoriesOverlap(A, LowerCase(A) + '\'));
    Check(EditionDirectoriesOverlap(A, A + '\Nested'));
    Check(EditionDirectoriesOverlap(A + '\Nested', A));
    Check(EditionDirectoriesOverlap(A, A + '\..\RestaurantPOS14'));
    Check(not EditionDirectoriesOverlap('', ''));
    Check(not IsInPlaceUpgrade(OtherUninstallKey, A, '', A));
    Check(not CanRetainMissingLegacy(OtherUninstallKey, B, B + '\unins000.exe', A));
    Check(IsInPlaceUpgrade(CurrentUninstallKey, A, '', A));
    if not SaveStringToFile(Report, 'PASS|EditionInstallerPolicy|{#Edition}|Checks=' + IntToStr(Checks), False) then RaiseException('Could not save report');
  except
    SaveStringToFile(Report, 'FAIL|' + GetExceptionMessage, False);
  end;
end;
