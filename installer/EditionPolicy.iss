{ Shared by product setup and the non-installing edition policy fixture. }
function EditionDirectoriesOverlap(const Left, Right: String): Boolean;
var
  A, B: String;
begin
  Result := False;
  if (CleanInstallDirectory(Left) = '') or (CleanInstallDirectory(Right) = '') then exit;
  A := UpperCase(AddBackslash(ExpandFileName(CleanInstallDirectory(Left))));
  B := UpperCase(AddBackslash(ExpandFileName(CleanInstallDirectory(Right))));
  Result := (Pos(A, B) = 1) or (Pos(B, A) = 1);
end;
