# Webhook Examples

Each language folder uses a fictional subscription provider. The sample event
below includes fields used by the different stacks. Adapt the adapter to the
sender's authentication scheme, event identity and payload format.

```json
{
  "id": "evt_1",
  "event_type": "subscription.updated",
  "content": {
    "id": "sub_1",
    "customer_id": "customer_1",
    "plan_id": "plan_1",
    "status": "active",
    "version": 18
  }
}
```

- `python/django`
- `java/spring`
- `go/net-http`
- [Node.js / Express](./node/express/README.md)
- [PHP / Laravel](./php/laravel/README.md)
- [C# / ASP.NET Core](./csharp/aspnet-core/README.md)

The examples cover these topics:

- `authentication`
- `validation`
- `reliability`
- `idempotency`
- `consistency`
- `recoverability`
- `observability`
- `architecture`
