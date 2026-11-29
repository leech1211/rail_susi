// Unity Web(WebGL) 빌드를 로컬에서 실행하기 위한 간단한 정적 서버.
// Release 빌드는 Brotli(.br)로 압축되어 있어, 서버가 "Content-Encoding: br" 헤더를 붙여 줘야 브라우저가 풀 수 있다.
// 사용법:  node Tools/serve-web.mjs [빌드 폴더=Builds/Web] [포트=8080]
import http from "node:http";
import fs from "node:fs";
import path from "node:path";

const root = path.resolve(process.argv[2] ?? "Builds/Web");
const port = Number(process.argv[3] ?? 8080);

const types = {
  ".html": "text/html; charset=utf-8",
  ".js": "application/javascript",
  ".wasm": "application/wasm",
  ".data": "application/octet-stream",
  ".json": "application/json",
  ".css": "text/css",
  ".png": "image/png",
  ".ico": "image/x-icon",
  ".symbols.json": "application/json",
};

function contentType(file) {
  // index.framework.js.br → .js, index.wasm.br → .wasm
  const base = file.replace(/\.(br|gz|unityweb)$/, "");
  return types[path.extname(base)] ?? "application/octet-stream";
}

http.createServer((req, res) => {
  const urlPath = decodeURIComponent(new URL(req.url, "http://localhost").pathname);
  let file = path.join(root, urlPath === "/" ? "index.html" : urlPath);
  if (!file.startsWith(root) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) {
    res.writeHead(404); res.end("not found"); return;
  }
  const headers = { "Content-Type": contentType(file), "Cache-Control": "no-cache" };
  if (file.endsWith(".br")) headers["Content-Encoding"] = "br";
  else if (file.endsWith(".gz")) headers["Content-Encoding"] = "gzip";
  res.writeHead(200, headers);
  fs.createReadStream(file).pipe(res);
}).listen(port, () => console.log(`Serving ${root} at http://localhost:${port}`));
