using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class GuardTests
{
    [Fact]
    public void AgainstNullOrWhiteSpace_ValidValue_ReturnsValue()
    {
        Assert.Equal("value", Guard.AgainstNullOrWhiteSpace("value", "param"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AgainstNullOrWhiteSpace_NullOrWhiteSpace_ThrowsDomainException(string? value)
    {
        Assert.Throws<DomainException>(() => Guard.AgainstNullOrWhiteSpace(value, "param"));
    }

    [Fact]
    public void EnforceMaxLength_ValueAtLimit_ReturnsValue()
    {
        string value = new('a', 100);

        Assert.Equal(value, Guard.EnforceMaxLength(value, 100, "param"));
    }

    [Fact]
    public void EnforceMaxLength_ValueBeyondLimit_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Guard.EnforceMaxLength(new string('a', 101), 100, "param"));
    }

    [Fact]
    public void EnforceMaxLength_NullValue_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => Guard.EnforceMaxLength(null!, 100, "param"));
    }

    [Fact]
    public void AgainstNull_ValidReference_ReturnsReference()
    {
        object value = new();

        Assert.Same(value, Guard.AgainstNull(value, "param"));
    }

    [Fact]
    public void AgainstNull_NullReference_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Guard.AgainstNull(null, "param"));
    }

    [Fact]
    public void AgainstEmpty_NonEmptyGuid_ReturnsValue()
    {
        Guid value = Guid.NewGuid();

        Assert.Equal(value, Guard.AgainstEmpty(value, "param"));
    }

    [Fact]
    public void AgainstEmpty_EmptyGuid_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Guard.AgainstEmpty(Guid.Empty, "param"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(42)]
    public void AgainstNegative_NonNegativeValue_ReturnsValue(int value)
    {
        Assert.Equal(value, Guard.AgainstNegative(value, "param"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-42)]
    public void AgainstNegative_NegativeValue_ThrowsDomainException(int value)
    {
        Assert.Throws<DomainException>(() => Guard.AgainstNegative(value, "param"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(10)]
    public void AgainstOutOfRange_ValueInRange_ReturnsValue(int value)
    {
        Assert.Equal(value, Guard.AgainstOutOfRange(value, 0, 10, "param"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public void AgainstOutOfRange_ValueOutsideRange_ThrowsDomainException(int value)
    {
        Assert.Throws<DomainException>(() => Guard.AgainstOutOfRange(value, 0, 10, "param"));
    }

    [Fact]
    public void AgainstEmpty_CollectionWithEntries_ReturnsEntries()
    {
        IReadOnlyCollection<int> result = Guard.AgainstEmpty((IEnumerable<int>)[1, 2, 3], "param");

        Assert.Equal(new[] { 1, 2, 3 }, result);
    }

    [Fact]
    public void AgainstEmpty_NullCollection_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Guard.AgainstEmpty<int>(null, "param"));
    }

    [Fact]
    public void AgainstEmpty_EmptyCollection_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Guard.AgainstEmpty<int>([], "param"));
    }

    [Fact]
    public void AgainstEmpty_ReturnsReadOnlyCopyUnaffectedByCallerMutation()
    {
        var source = new List<int> { 1, 2, 3 };

        IReadOnlyCollection<int> result = Guard.AgainstEmpty(source, "param");
        source.Clear();

        Assert.Equal(3, result.Count);
    }
}
