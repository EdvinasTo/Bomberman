namespace Server.src.Patterns.ChainOfResponsibility;

public abstract class ActionHandler
{
    private ActionHandler? _next;

    public ActionHandler SetNext(ActionHandler next)
    {
        _next = next;
        return next;
    }

    public bool Handle(ActionContext ctx) =>
        Check(ctx) && (_next?.Handle(ctx) ?? true);

    protected abstract bool Check(ActionContext ctx);
}
