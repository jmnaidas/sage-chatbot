using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Sage.Api;
using Sage.Desktop;
using Xunit;

public class CorrectionTests
{
    [Fact] public void ConflictUsesDocumentedAlternative()
    {
        var selection=HotkeyRules.Register(HotkeyBinding.Default,b=>b==HotkeyBinding.Default?(false,1409):(true,0));
        Assert.Equal(HotkeyBinding.Alternative,selection.Active);Assert.Equal(2,selection.Attempts.Count);Assert.Equal(1409,selection.Attempts[0].Error);
    }
    [Fact] public void SuccessfulDefaultDoesNotRegisterAnotherShortcut()
    {
        var selection=HotkeyRules.Register(HotkeyBinding.Default,_=>(true,0));Assert.Equal(HotkeyBinding.Default,selection.Active);Assert.Single(selection.Attempts);
    }
    [Fact] public void BothConflictsRemainUnavailable() { var selection=HotkeyRules.Register(HotkeyBinding.Default,_=>(false,1409));Assert.Null(selection.Active);Assert.Equal(2,selection.Attempts.Count); }
    [Fact] public void OtherWin32ErrorsDoNotSilentlyChangeShortcut() { var selection=HotkeyRules.Register(HotkeyBinding.Default,_=>(false,5));Assert.Null(selection.Active);Assert.Single(selection.Attempts); }
    [Theory][InlineData("Ctrl+Shift+F11",6u,122u)][InlineData("ctrl+alt+space",3u,32u)][InlineData("Ctrl+J",2u,74u)]
    public void CentralConfigurationParses(string value,uint mods,uint key){var binding=HotkeyBinding.Parse(value);Assert.NotNull(binding);Assert.Equal(mods,binding.Modifiers);Assert.Equal(key,binding.Key);}
    [Theory][InlineData("Win+Space")][InlineData("Ctrl+Ctrl+Space")][InlineData("Shift+A")][InlineData("Ctrl++Space")][InlineData("Ctrl+F13")][InlineData("Ctrl+Run")]
    public void InvalidShortcutIsRejected(string value)=>Assert.Null(HotkeyBinding.Parse(value));
    [Theory][InlineData(null)][InlineData("")][InlineData("short")][InlineData("longbutlowercase1!")][InlineData("LONGUPPERCASE1!")][InlineData("NoDigitsHere!!")][InlineData("NoSymbolsHere123")]
    public async Task InvalidOwnerPasswordReturnsIdentityErrorsWithoutThrowing(string? password)
    {
        var services=new ServiceCollection();services.AddLogging();services.AddIdentityCore<IdentityUser>(o=>o.Password.RequiredLength=12).AddUserStore<TestOwnerStore>();
        await using var provider=services.BuildServiceProvider();using var scope=provider.CreateScope();
        var result=await OwnerProvisioning.CreateAsync(scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(),password);
        Assert.False(result.Succeeded);Assert.NotEmpty(result.Errors);if(!string.IsNullOrEmpty(password))Assert.All(result.Errors,e=>Assert.DoesNotContain(password,e.Description));
    }
    [Fact] public async Task ValidOwnerPasswordStillUsesIdentity()
    {
        var services=new ServiceCollection();services.AddLogging();services.AddIdentityCore<IdentityUser>(o=>o.Password.RequiredLength=12).AddUserStore<TestOwnerStore>();
        await using var provider=services.BuildServiceProvider();using var scope=provider.CreateScope();var users=scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var password="Aa1!"+Guid.NewGuid().ToString("N");Assert.True((await OwnerProvisioning.CreateAsync(users,password)).Succeeded);Assert.True(await users.CheckPasswordAsync((await users.FindByNameAsync("owner"))!,password));
    }
}
