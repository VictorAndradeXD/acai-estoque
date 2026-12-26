; Instalador do Açaí Estoque (Inno Setup 6).
; Gerado por scripts\gerar-instalador.ps1, que passa /DVersao=... e /DOrigem=...
;
; - Instala só para o usuário atual: não pede senha de administrador.
; - O mesmo instalador serve para instalar e para atualizar (rode por cima).
; - Se o app estiver aberto, fecha-o sozinho antes de atualizar.
; - Nunca toca nos dados (%APPDATA%\dev.victorandrade.acaiestoque), nem ao desinstalar.
; - Na primeira vez, remove a versão antiga (Tauri), preservando os dados.

#ifndef Versao
  #define Versao "0.0.0"
#endif
#ifndef Origem
  #define Origem "..\publicar\app"
#endif

[Setup]
AppId={{6F1E0C1A-3B7D-4E8A-9A57-ACA1E57A0001}
AppName=Açaí Estoque
AppVersion={#Versao}
AppVerName=Açaí Estoque {#Versao}
VersionInfoVersion={#Versao}
VersionInfoProductName=Açaí Estoque
VersionInfoDescription=Instalador do Açaí Estoque
DefaultDirName={userpf}\Acai Estoque
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\instaladores
OutputBaseFilename=AcaiEstoque-{#Versao}-instalador
SetupIconFile=..\src\AcaiEstoque\icone.ico
UninstallDisplayIcon={app}\AcaiEstoque.exe
UninstallDisplayName=Açaí Estoque
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; Se o app estiver aberto, o instalador o fecha sozinho (Restart Manager do Windows) antes de atualizar.
CloseApplications=force
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "atalho"; Description: "Criar atalho na área de trabalho"

[InstallDelete]
; Arquivos de versões anteriores que deixaram de existir não ficam para trás.
Type: filesandordirs; Name: "{app}\runtimes"
Type: files; Name: "{app}\*.dll"

[Files]
Source: "{#Origem}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.xml"

#ifdef Credenciais
; Instalador de uma loja: leva as credenciais do R2. Vão para a pasta temporária do instalador
; (apagada ao terminar) e o app as grava cifradas (DPAPI) para o usuário que está instalando.
Source: "{#Credenciais}"; DestDir: "{tmp}"; DestName: "nuvem-provisionar.json"; Flags: ignoreversion
#endif

[Icons]
Name: "{userprograms}\Açaí Estoque"; Filename: "{app}\AcaiEstoque.exe"
Name: "{userdesktop}\Açaí Estoque"; Filename: "{app}\AcaiEstoque.exe"; Tasks: atalho

[Run]
Filename: "{app}\AcaiEstoque.exe"; Description: "Abrir o Açaí Estoque"; Flags: nowait postinstall skipifsilent

[Code]
const
  ChaveTauri = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Acai Estoque';

function NetFramework48Instalado: Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
            and (Release >= 528040);
end;

function InitializeSetup: Boolean;
begin
  Result := NetFramework48Instalado;
  if not Result then
    MsgBox('Este computador não tem o .NET Framework 4.8, que já vem no Windows 10 (1903 ou mais novo) e no Windows 11.' + #13#10 +
           'Atualize o Windows pelo Windows Update e rode o instalador de novo.', mbCriticalError, MB_OK);
end;

{ Remove a versão anterior (Tauri) sem rodar o desinstalador dela e sem tocar nos dados,
  que ficam em %APPDATA%\dev.victorandrade.acaiestoque e continuam sendo usados. }
procedure RemoverVersaoTauri;
var
  Pasta: String;
  Codigo: Integer;
begin
  if not RegQueryStringValue(HKCU, ChaveTauri, 'InstallLocation', Pasta) or (Pasta = '') then
    Pasta := ExpandConstant('{localappdata}\Acai Estoque');
  Pasta := RemoveQuotes(Pasta);

  if not RegKeyExists(HKCU, ChaveTauri) and not FileExists(AddBackslash(Pasta) + 'acai-estoque.exe') then
    exit;

  Log('Removendo a versão anterior (Tauri) de ' + Pasta);
  { Pede para fechar; se não fechar em instantes, força (o banco SQLite aguenta). }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM acai-estoque.exe', '', SW_HIDE, ewWaitUntilTerminated, Codigo);
  Sleep(2000);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM acai-estoque.exe', '', SW_HIDE, ewWaitUntilTerminated, Codigo);
  Sleep(500);

  DeleteFile(AddBackslash(Pasta) + 'acai-estoque.exe');
  DeleteFile(AddBackslash(Pasta) + 'uninstall.exe');
  RemoveDir(Pasta);
  DeleteFile(ExpandConstant('{userprograms}\Acai Estoque.lnk'));
  DeleteFile(ExpandConstant('{userprograms}\Acai Estoque\Acai Estoque.lnk'));
  RemoveDir(ExpandConstant('{userprograms}\Acai Estoque'));
  DeleteFile(ExpandConstant('{userdesktop}\Acai Estoque.lnk'));
  RegDeleteKeyIncludingSubkeys(HKCU, ChaveTauri);
end;

#ifdef Credenciais
{ Grava as credenciais do backup na nuvem: o app as cifra para este usuário do Windows e apaga o arquivo. }
procedure ImportarCredenciaisNuvem;
var
  Arquivo: String;
  Codigo: Integer;
begin
  Arquivo := ExpandConstant('{tmp}\nuvem-provisionar.json');
  if not FileExists(Arquivo) then
    exit;
  if not Exec(ExpandConstant('{app}\AcaiEstoque.exe'), '--importar-nuvem "' + Arquivo + '"', '',
              SW_HIDE, ewWaitUntilTerminated, Codigo) or (Codigo <> 0) then
    Log('Credenciais da nuvem não importadas (código ' + IntToStr(Codigo) + ')');
  { O app já apaga; garante mesmo se ele não rodou. }
  DeleteFile(Arquivo);
end;
#endif

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    RemoverVersaoTauri;
#ifdef Credenciais
  if CurStep = ssPostInstall then
    ImportarCredenciaisNuvem;
#endif
end;
