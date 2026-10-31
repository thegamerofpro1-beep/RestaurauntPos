function ExpandUninstallEnvironment(const Value: String): String;
var
  I, Closing: Integer;
  Name, Replacement: String;
begin
  Result := Value;
  I := 1;
  while I <= Length(Result) do
  begin
    if Result[I] = '%' then
    begin
      Closing := I + 1;
      while (Closing <= Length(Result)) and (Result[Closing] <> '%') do Closing := Closing + 1;
      if Closing <= Length(Result) then
      begin
        Name := Copy(Result, I + 1, Closing - I - 1);
        Replacement := GetEnv(Name);
        if Replacement <> '' then
        begin
          Result := Copy(Result, 1, I - 1) + Replacement + Copy(Result, Closing + 1, MaxInt);
          I := I + Length(Replacement);
        end
        else I := Closing + 1;
      end
      else I := I + 1;
    end
    else I := I + 1;
  end;
end;

function CleanInstallDirectory(const Value: String): String;
begin
  Result := Trim(ExpandUninstallEnvironment(Value));
  if Length(Result) >= 2 then
    if (Result[1] = '"') and (Result[Length(Result)] = '"') then
      Result := Copy(Result, 2, Length(Result) - 2);
end;

function IsUninstallerName(const FileName: String): Boolean;
var
  Leaf: String;
begin
  Leaf := UpperCase(ExtractFileName(FileName));
  Result := (Pos('UNINS', Leaf) = 1) and (CompareText(ExtractFileExt(Leaf), '.exe') = 0);
end;

procedure SplitCommandLine(const CommandLine: String; var FileName, Parameters: String);
var
  Work, Candidate: String;
  I, P: Integer;
begin
  Work := Trim(ExpandUninstallEnvironment(CommandLine));
  FileName := '';
  Parameters := '';
  if Work = '' then exit;
  if Work[1] = '"' then
  begin
    Delete(Work, 1, 1);
    P := Pos('"', Work);
    if P > 0 then
    begin
      Candidate := Copy(Work, 1, P - 1);
      if IsUninstallerName(Candidate) then
      begin
        FileName := Candidate;
        Parameters := Trim(Copy(Work, P + 1, MaxInt));
      end;
    end;
    exit;
  end;
  { An unquoted Program Files path must not become C:\Program or C:\Program.exe. }
  for I := 1 to Length(Work) - 3 do
    if CompareText(Copy(Work, I, 4), '.exe') = 0 then
      if (I + 3 = Length(Work)) or (Copy(Work, I + 4, 1) = ' ') or (Copy(Work, I + 4, 1) = #9) then
      begin
        Candidate := Trim(Copy(Work, 1, I + 3));
        if IsUninstallerName(Candidate) then
        begin
          FileName := Candidate;
          Parameters := Trim(Copy(Work, I + 4, MaxInt));
          exit;
        end;
      end;
end;

function ResolveUninstallerFile(const InstallDirectory: String; var FileName: String): Boolean;
var
  Candidate: String;
begin
  Result := False;
  if not IsUninstallerName(FileName) then exit;
  if FileExists(FileName) then
  begin
    Result := True;
    exit;
  end;
  if CleanInstallDirectory(InstallDirectory) <> '' then
  begin
    Candidate := AddBackslash(CleanInstallDirectory(InstallDirectory)) + ExtractFileName(FileName);
    if FileExists(Candidate) then
    begin
      FileName := Candidate;
      Result := True;
    end;
  end;
end;

function SameInstallDirectory(const Left, Right: String): Boolean;
begin
  Result := (CleanInstallDirectory(Left) <> '') and (CleanInstallDirectory(Right) <> '') and
    (CompareText(RemoveBackslashUnlessRoot(ExpandFileName(CleanInstallDirectory(Left))),
      RemoveBackslashUnlessRoot(ExpandFileName(CleanInstallDirectory(Right)))) = 0);
end;

function CanRetainMissingLegacy(const KeyName, Directory, UninstallerFile, TargetDirectory: String): Boolean;
begin
  Result := ((CompareText(KeyName, CurrentUninstallKey) = 0) or
    (CompareText(KeyName, LegacyUninstallKey) = 0)) and
    (CleanInstallDirectory(Directory) <> '') and
    (not SameInstallDirectory(Directory, TargetDirectory)) and
    IsUninstallerName(UninstallerFile) and (not FileExists(UninstallerFile)) and
    FileExists(AddBackslash(CleanInstallDirectory(Directory)) + 'RestaurantPOS14.exe');
end;

function CanRetainLegacyFont(const KeyName, Directory: String): Boolean;
begin
  Result := ((CompareText(KeyName, CurrentUninstallKey) = 0) or
    (CompareText(KeyName, LegacyUninstallKey) = 0)) and
    (CleanInstallDirectory(Directory) <> '') and
    FileExists(AddBackslash(CleanInstallDirectory(Directory)) + 'RestaurantPOS14.exe') and
    FileExists(AddBackslash(CleanInstallDirectory(Directory)) + 'IDAutomationHC39M.ttf');
end;

function IsInPlaceUpgrade(const KeyName, InstallDirectory,
  UninstallerFile, TargetDirectory: String): Boolean;
var
  PreviousDirectory: String;
begin
  PreviousDirectory := InstallDirectory;
  if Trim(PreviousDirectory) = '' then
    PreviousDirectory := ExtractFileDir(UninstallerFile);
  Result := (CompareText(KeyName, CurrentUninstallKey) = 0) and
    SameInstallDirectory(PreviousDirectory, TargetDirectory);
end;

function RunningPosProcesses: String;
var
  Locator, Services, Processes, Process: Variant;
  I: Integer;
begin
  Result := '';
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Services := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Services.ExecQuery(
      'SELECT Name,ProcessId FROM Win32_Process WHERE Name=''RestaurantPOS14.exe''');
    for I := 0 to Processes.Count - 1 do
    begin
      Process := Processes.ItemIndex(I);
      if Result <> '' then Result := Result + ', ';
      Result := Result + Process.Name + ' (PID ' + IntToStr(Process.ProcessId) + ')';
    end;
  except
    { Restart Manager still checks file users if WMI is unavailable. No process is killed. }
    Log('Optional POS process listing unavailable: ' + GetExceptionMessage);
  end;
end;
