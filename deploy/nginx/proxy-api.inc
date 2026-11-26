# Incluído pelas locations /api: a API confia em X-Forwarded-* só vindos da rede do Docker (Proxy:RedesConfiaveis).
proxy_pass http://api:8080;
proxy_http_version 1.1;
proxy_set_header Host $host;
proxy_set_header X-Forwarded-For $remote_addr;
proxy_set_header X-Forwarded-Proto $scheme;
proxy_set_header X-Correlation-Id $request_id;
proxy_read_timeout 30s;
# Os mesmos cabeçalhos vêm do server do Nginx; esconde os da API para não duplicar (CSP e Cache-Control da API ficam).
proxy_hide_header X-Content-Type-Options;
proxy_hide_header X-Frame-Options;
proxy_hide_header Referrer-Policy;
proxy_hide_header Permissions-Policy;
