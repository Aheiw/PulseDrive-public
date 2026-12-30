@echo off
setlocal
pushd "%~dp0" || exit /b 1
rem Use the existing workspace toolchain when available. Otherwise use Cargo on PATH.
if exist "..\artifacts\rust-check\bin\cargo.exe" (
    set "PATH=%~dp0..\artifacts\rust-check\bin;%PATH%"
    set "CARGO_HOME=%~dp0..\artifacts\rust-check\cache"
)
if not defined CARGO_TARGET_DIR set "CARGO_TARGET_DIR=%~dp0target"
cargo fmt --all --check || goto failed
cargo clippy --offline --release --locked --all-targets --all-features -- -D warnings || goto failed
cargo test --offline --release --locked || goto failed
if /i "%~1"=="--native-tray" (
    cargo test --offline --release --locked --features native-tray-test --test native_tray -- --ignored --nocapture || goto failed
)
cargo build --offline --release --locked || goto failed
echo Release: "%CARGO_TARGET_DIR%\release\pulsedrive.exe"
popd
exit /b 0

:failed
popd
exit /b 1
