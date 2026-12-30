use std::process::Command;

#[test]
#[ignore = "需要可交互的 Windows 桌面和系统托盘"]
fn native_tray_lifecycle() {
    // Run the event loop on the application's main thread. The child can still
    // fail during native teardown after all the window assertions have passed.
    let output = Command::new(env!("CARGO_BIN_EXE_pulsedrive"))
        .args(["--offline", "--test-tray"])
        .output()
        .expect("无法启动离线托盘测试");
    eprint!("{}", String::from_utf8_lossy(&output.stderr));
    assert!(
        output.status.success(),
        "托盘进程退出异常，{}",
        output.status
    );
    assert_eq!(
        String::from_utf8_lossy(&output.stdout).trim(),
        "native_tray_lifecycle ok",
        "托盘检查未完成"
    );
}
