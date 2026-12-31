// Sem biblioteca padrão. Do CRT só entram memcpy, memset e __chkstk, estáticos: o .exe depende apenas de DLLs do Windows.
fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    for a in ["/SUBSYSTEM:WINDOWS", "/ENTRY:inicio", "/NODEFAULTLIB", "/STACK:1048576,16384", "/OPT:REF,ICF", "/MANIFEST:NO", "/DEBUG:NONE", "kernel32.lib", "libvcruntime.lib", "libcmt.lib", "hid.lib", "cfgmgr32.lib", "powrprof.lib"] {
        println!("cargo:rustc-link-arg-bins={a}");
    }
}
