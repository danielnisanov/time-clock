# Spike 001: TimeAPI.io sample responses

Evidence for the time provider decision (`DECISIONS.md`, Decision 3). These are real responses from the live API, captured with `curl -i` on 2026-11-16 at about 14:20 UTC. The bodies are unchanged. Only the `Server`, `Connection` and `Transfer-Encoding` headers were removed.

The Time.now responses from the spike are not stored here because they include the caller's IP address.

## 1. Chosen endpoint: current time in Europe/Zurich

```
GET https://timeapi.io/api/v1/time/current/zone?timezone=Europe/Zurich
```

```
HTTP/1.1 200 OK
Date: Mon, 16 Nov 2026 14:20:18 GMT
Content-Type: application/json; charset=utf-8

{"date_time":"2026-11-16T15:20:18.486530+01:00","date":"2026-11-16","time":"15:20:18.486530","day_of_week":"Monday","dst_active":false,"timezone":"Europe/Zurich","utc_offset_seconds":3600}
```

Observations:

- `date_time` carries an explicit offset (`+01:00`), so the instant is unambiguous: `2026-11-16T14:20:18.486530Z`.
- The offset in `date_time` matches `utc_offset_seconds` (3600).
- `+01:00` matches the Zurich rules for this date (CET, no DST in November).
- `date_time` agrees with the HTTP `Date` header (14:20:18 UTC).

## 2. Chosen endpoint: unknown time zone

```
GET https://timeapi.io/api/v1/time/current/zone?timezone=Europe/Nowhere
```

```
HTTP/1.1 400 Bad Request
Date: Mon, 16 Nov 2026 14:20:18 GMT
Content-Type: text/plain; charset=utf-8

Invalid Timezone
```

Observation: the body is plain text, while the provider's OpenAPI document (`/swagger/v1/swagger.json`) describes a ProblemDetails body for `400`. This is why error responses are classified by status code only.

## 3. Legacy endpoint (rejected)

```
GET https://timeapi.io/api/time/current/zone?timeZone=Europe%2FZurich
```

```
HTTP/1.1 200 OK
Date: Mon, 16 Nov 2026 14:20:19 GMT
Content-Type: application/json; charset=utf-8

{"year":2026,"month":11,"day":16,"hour":15,"minute":20,"seconds":19,"milliSeconds":178,"dateTime":"2026-11-16T15:20:19.1780102","date":"11/16/2026","time":"15:20","timeZone":"Europe/Zurich","dayOfWeek":"Monday","dstActive":false}
```

Observation: `dateTime` has no offset. During the autumn fall-back hour the same local time occurs twice, so this endpoint must not be used.
