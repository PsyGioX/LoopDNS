// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
use std::{collections::hash_map::RandomState, hash::{BuildHasher, Hasher}, ffi::{c_void, CStr}, net::{IpAddr, Ipv4Addr, Ipv6Addr, UdpSocket}, ptr::{null, null_mut}, time::{Duration, Instant}};
type H = *mut c_void;

#[link(name = "iphlpapi")]
extern "system" {
    fn IcmpCreateFile() -> H;
    fn IcmpCloseHandle(h: H) -> i32;
    fn Icmp6CreateFile() -> H;
    fn Icmp6SendEcho2(h: H, event: H, apc: *const c_void, ctx: *const c_void, src: *const SockAddrIn6, dst: *const SockAddrIn6,
        d: *const u8, n: u16, o: *const c_void, r: *mut u32, rn: u32, ms: u32) -> u32;
    fn IcmpSendEcho(h: H, ip: u32, d: *const u8, n: u16, o: *const c_void, r: *mut u32, rn: u32, ms: u32) -> u32;
}
#[link(name = "winhttp")]
extern "system" {
    fn WinHttpOpen(a: *const u16, t: u32, p: *const u16, b: *const u16, f: u32) -> H;
    fn WinHttpSetTimeouts(h: H, r: i32, c: i32, s: i32, v: i32) -> i32;
    fn WinHttpConnect(s: H, host: *const u16, port: u16, r: u32) -> H;
    fn WinHttpOpenRequest(c: H, m: *const u16, path: *const u16, v: *const u16, rf: *const u16, a: *const *const u16, f: u32) -> H;
    fn WinHttpSendRequest(r: H, h: *const u16, hn: u32, d: *const u8, dn: u32, total: u32, ctx: usize) -> i32;
    fn WinHttpReceiveResponse(r: H, x: *mut c_void) -> i32;
    fn WinHttpQueryHeaders(r: H, level: u32, name: *const u16, buf: *mut u32, len: *mut u32, idx: *mut u32) -> i32;
    fn WinHttpReadData(r: H, buf: *mut u8, n: u32, read: *mut u32) -> i32;
    fn WinHttpCloseHandle(h: H) -> i32;
}

#[repr(C)]
struct SockAddrIn6 { family: u16, port: u16, flow: u32, addr: [u8; 16], scope: u32 }
const AF_INET6: u16 = 23;

// A-запрос для нужного домена
const QUERY: &[u8] = b"\x4c\x44\x01\x00\x00\x01\x00\x00\x00\x00\x00\x00\x07example\x03com\x00\x00\x01\x00\x01";

unsafe fn text<'a>(p: *const u8) -> &'a str { if p.is_null() { "" } else { CStr::from_ptr(p.cast()).to_str().unwrap_or("") } }
fn wide(s: &str) -> Vec<u16> { s.encode_utf16().chain([0]).collect() }
fn query(domain: &str) -> Vec<u8> {
    let mut q = QUERY[..12].to_vec();
    let id = (RandomState::new().build_hasher().finish() as u16).to_be_bytes();
    q[..2].copy_from_slice(&id);
    for l in domain.split('.') { q.push(l.len().min(63) as u8); q.extend(l.bytes().take(63)); }
    q.extend([0, 0, 1, 0, 1]);
    q
}
fn ok(a: &[u8], q: &[u8]) -> bool { a.len() >= q.len() && a[..2] == q[..2] && a[12..q.len()].eq_ignore_ascii_case(&q[12..]) && a[2] & 0x80 != 0 && a[3] & 0x0f == 0 }

/// ICMP ping, мс; -1 = нет ответа
#[no_mangle]
pub unsafe extern "C" fn ld_ping(ip: *const u8) -> f64 {
    match text(ip).parse::<IpAddr>() {
        Ok(IpAddr::V4(a)) => ping4(a),
        Ok(IpAddr::V6(a)) => ping6(a),
        Err(_) => -1.0,
    }
}

unsafe fn ping6(ip: Ipv6Addr) -> f64 {
    let h = Icmp6CreateFile();
    if h as isize == -1 { return -1.0; }
    // пустой адрес источника: Windows выберет его сама
    let source = SockAddrIn6 { family: AF_INET6, port: 0, flow: 0, addr: [0; 16], scope: 0 };
    let target = SockAddrIn6 { family: AF_INET6, port: 0, flow: 0, addr: ip.octets(), scope: 0 };
    let mut r = [0u32; 64];
    let n = Icmp6SendEcho2(h, null_mut(), null(), null(), &source, &target, QUERY.as_ptr(), 32.min(QUERY.len()) as u16, null(), r.as_mut_ptr(), 256, 1000);
    IcmpCloseHandle(h);
    // ICMPV6_ECHO_REPLY: адрес занимает 28 байт, дальше статус и время
    if n > 0 && r[7] == 0 { r[8] as f64 } else { -1.0 }
}

unsafe fn ping4(ip: Ipv4Addr) -> f64 {
    let h = IcmpCreateFile();
    if h as isize == -1 { return -1.0; }
    let mut r = [0u32; 64];
    let n = IcmpSendEcho(h, u32::from_ne_bytes(ip.octets()), QUERY.as_ptr(), 32.min(QUERY.len()) as u16, null(), r.as_mut_ptr(), 256, 1000);
    IcmpCloseHandle(h);
    if n > 0 && r[1] == 0 { r[2] as f64 } else { -1.0 }
}

/// Обычный DNS (UDP/53), мс
#[no_mangle]
pub unsafe extern "C" fn ld_dns(ip: *const u8, domain: *const u8) -> f64 {
    let run = || -> std::io::Result<f64> {
        let v6 = text(ip).parse::<IpAddr>().is_ok_and(|a| a.is_ipv6());
        let s = UdpSocket::bind(if v6 { "[::]:0" } else { "0.0.0.0:0" })?;
        s.set_read_timeout(Some(Duration::from_millis(1500)))?;
        s.connect((text(ip), 53))?;
        let t = Instant::now();
        let q = query(text(domain));
        s.send(&q)?;
        let mut b = [0u8; 512];
        let n = s.recv(&mut b)?;
        Ok(if ok(&b[..n], &q) { t.elapsed().as_secs_f64() * 1000.0 } else { -1.0 })
    };
    run().unwrap_or(-1.0)
}

unsafe fn post(conn: H, path: &[u16], q: &[u8]) -> bool {
    let r = WinHttpOpenRequest(conn, wide("POST").as_ptr(), path.as_ptr(), null(), null(), null(), 0x0080_0000);
    if r.is_null() { return false; }
    let h = wide("Content-Type: application/dns-message\r\nAccept: application/dns-message");
    let n = q.len() as u32;
    let (mut status, mut len, mut read, mut b) = (0u32, 4u32, 0u32, [0u8; 512]);
    let good = WinHttpSendRequest(r, h.as_ptr(), u32::MAX, q.as_ptr(), n, n, 0) != 0
        && WinHttpReceiveResponse(r, null_mut()) != 0
        && WinHttpQueryHeaders(r, 19 | 0x2000_0000, null(), &mut status, &mut len, null_mut()) != 0
        && status == 200
        && WinHttpReadData(r, b.as_mut_ptr(), 512, &mut read) != 0
        && ok(&b[..read as usize], q);
    WinHttpCloseHandle(r);
    good
}

/// DoH, мс (второй запрос по уже открытому соединению)
#[no_mangle]
pub unsafe extern "C" fn ld_doh(url: *const u8, domain: *const u8) -> f64 {
    let Some(rest) = text(url).strip_prefix("https://") else { return -1.0 };
    let (host, path) = rest.split_once('/').unwrap_or((rest, "dns-query"));
    let s = WinHttpOpen(wide("LoopDNS").as_ptr(), 4, null(), null(), 0);
    if s.is_null() { return -1.0; }
    WinHttpSetTimeouts(s, 2000, 2000, 2000, 2000);
    let c = WinHttpConnect(s, wide(host).as_ptr(), 443, 0);
    let path = wide(&format!("/{path}"));
    let mut ms = -1.0;
    if !c.is_null() && post(c, &path, &query(text(domain))) {
        let t = Instant::now();
        if post(c, &path, &query(text(domain))) { ms = t.elapsed().as_secs_f64() * 1000.0; }
    }
    if !c.is_null() { WinHttpCloseHandle(c); }
    WinHttpCloseHandle(s);
    ms
}
