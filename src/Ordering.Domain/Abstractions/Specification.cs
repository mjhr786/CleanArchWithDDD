using System.Linq.Expressions;

namespace Ordering.Domain.Abstractions;

/// <summary>
/// A named, reusable business rule ("an order that is still open") expressed as an expression tree.
/// The same rule can then be checked in memory (<see cref="IsSatisfiedBy"/>) and translated to a query
/// by a repository implementation, so the rule is written once.
/// Combine with <see cref="And"/>, <see cref="Or"/>, <see cref="Not"/>.
/// See docs/03-domain-layer/domain-services-and-specifications.md.
/// </summary>
public abstract class Specification<T>
{
    private Func<T, bool>? _compiled;

    public abstract Expression<Func<T, bool>> ToExpression();

    public bool IsSatisfiedBy(T candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        _compiled ??= ToExpression().Compile();
        return _compiled(candidate);
    }

    public Specification<T> And(Specification<T> other) => Combine(other, Expression.AndAlso);

    public Specification<T> Or(Specification<T> other) => Combine(other, Expression.OrElse);

    public Specification<T> Not()
    {
        var expression = ToExpression();
        return new ExpressionSpecification(
            Expression.Lambda<Func<T, bool>>(Expression.Not(expression.Body), expression.Parameters));
    }

    private Specification<T> Combine(Specification<T> other, Func<Expression, Expression, BinaryExpression> operation)
    {
        ArgumentNullException.ThrowIfNull(other);
        var left = ToExpression();
        var right = other.ToExpression();

        // Both lambdas have their own parameter object; make the right body use the left parameter.
        var rightBody = new ParameterReplacer(right.Parameters[0], left.Parameters[0]).Visit(right.Body);
        return new ExpressionSpecification(
            Expression.Lambda<Func<T, bool>>(operation(left.Body, rightBody), left.Parameters));
    }

    private sealed class ExpressionSpecification(Expression<Func<T, bool>> expression) : Specification<T>
    {
        public override Expression<Func<T, bool>> ToExpression() => expression;
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
