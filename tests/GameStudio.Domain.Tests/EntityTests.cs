using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class EntityTests
{
    private sealed class FirstEntity : Entity
    {
        public FirstEntity(Guid id)
            : base(id)
        {
        }
    }

    private sealed class SecondEntity : Entity
    {
        public SecondEntity(Guid id)
            : base(id)
        {
        }
    }

    private sealed class ExposingEntity : Entity
    {
        public ExposingEntity(Guid id)
            : base(id)
        {
        }

        public void Publish(IDomainEvent domainEvent)
        {
            RaiseDomainEvent(domainEvent);
        }
    }

    private sealed class TestDomainEvent : DomainEvent
    {
    }

    [Fact]
    public void Equality_SameTypeAndSameId_EntitiesAreEqual()
    {
        Guid id = Guid.NewGuid();
        var first = new FirstEntity(id);
        var second = new FirstEntity(id);

        Assert.Equal(first, second);
        Assert.True(first == second);
        Assert.False(first != second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equality_SameInstance_IsEqual()
    {
        var entity = new FirstEntity(Guid.NewGuid());
        Entity sameEntity = entity;

        Assert.Equal(entity, sameEntity);
        Assert.True(entity == sameEntity);
    }

    [Fact]
    public void Equality_DifferentTypesWithSameId_EntitiesAreNotEqual()
    {
        Guid id = Guid.NewGuid();
        var first = new FirstEntity(id);
        var second = new SecondEntity(id);

        Assert.False(first.Equals(second));
        Assert.False(first == second);
    }

    [Fact]
    public void Equality_SameTypeWithDifferentIds_EntitiesAreNotEqual()
    {
        var first = new FirstEntity(Guid.NewGuid());
        var second = new FirstEntity(Guid.NewGuid());

        Assert.NotEqual(first, second);
        Assert.True(first != second);
    }

    [Fact]
    public void Equality_NullOperands_CompareToNull()
    {
        FirstEntity? nullEntity = null;

        Assert.True(nullEntity == null);
        Assert.False(nullEntity != null);

        var entity = new FirstEntity(Guid.NewGuid());

        Assert.False(entity == null);
        Assert.True(entity != null);
        Assert.False(nullEntity == entity);
        Assert.True(nullEntity != entity);
    }

    [Fact]
    public void Equality_NonEntityObject_IsNotEqual()
    {
        var entity = new FirstEntity(Guid.NewGuid());

        Assert.NotEqual(entity, new object());
        Assert.False(entity.Equals(null));
    }

    [Fact]
    public void Constructor_EmptyGuid_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => new FirstEntity(Guid.Empty));
    }

    [Fact]
    public void Constructor_WithoutId_GeneratesFreshId()
    {
        var entity = new ExposingEntity(Guid.NewGuid());

        Assert.NotEqual(Guid.Empty, entity.Id);
    }

    [Fact]
    public void RaiseDomainEvent_ValidEvent_QueuesEventForDispatch()
    {
        var entity = new ExposingEntity(Guid.NewGuid());
        var domainEvent = new TestDomainEvent();

        entity.Publish(domainEvent);

        IDomainEvent queued = Assert.Single(entity.DomainEvents);
        Assert.Same(domainEvent, queued);
    }

    [Fact]
    public void RaiseDomainEvent_NullEvent_IsIgnored()
    {
        var entity = new ExposingEntity(Guid.NewGuid());

        entity.Publish(null!);

        Assert.Empty(entity.DomainEvents);
    }

    [Fact]
    public void ClearDomainEvents_QueuedEvents_RemovesAllEvents()
    {
        var entity = new ExposingEntity(Guid.NewGuid());
        entity.Publish(new TestDomainEvent());
        entity.Publish(new TestDomainEvent());

        entity.ClearDomainEvents();

        Assert.Empty(entity.DomainEvents);
    }

    [Fact]
    public void DomainEvent_Constructor_StampsOccurredOnUtc()
    {
        DateTimeOffset before = DateTimeOffset.UtcNow;

        var domainEvent = new TestDomainEvent();

        DateTimeOffset after = DateTimeOffset.UtcNow;

        Assert.InRange(domainEvent.OccurredOnUtc, before, after);
    }
}
