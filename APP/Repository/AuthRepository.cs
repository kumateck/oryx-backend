using APP.IRepository;
using APP.Services.Token;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.EntityFrameworkCore;
using APP.Extensions;
using APP.Services.Email;
using AutoMapper;
using DOMAIN.Entities.Auth;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using MassTransit;
using Microsoft.AspNetCore.Http;
using SHARED;
using ForgotPasswordRequest = DOMAIN.Entities.Auth.ForgotPasswordRequest;

namespace APP.Repository;

public class AuthRepository(IEmailService emailService, ApplicationDbContext context, UserManager<User> userManager, IJwtService jwtService,
    IPublishEndpoint publishEndpoint, IMapper mapper, IHttpContextAccessor httpContextAccessor)
    : IAuthRepository
{
    private static Error AccountDisabled =>
        Error.Failure("Login.Disabled", "You are not authorised to login. Please contact your administrator. ");

    public async Task<Result<LoginResponse>> Login(LoginRequest request)
    {
        var user = await context.Users.FirstOrDefaultAsync(item => item.Email == request.Email);

        if (user == null || user.IsDeleted())
        {
            return UserErrors.IncorrectCredentials;
        }

        if (user.IsDisabled)
        {
            return AccountDisabled;
        }

        if (user.PasswordHash == null) return UserErrors.IncorrectCredentials;
        var verifyRes = userManager.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        switch (verifyRes)
        {
            case PasswordVerificationResult.SuccessRehashNeeded:
                {
                    var hashPassword = userManager.PasswordHasher.HashPassword(user, request.Password);
                    user.PasswordHash = hashPassword;
                    context.Users.Update(user);
                    await context.SaveChangesAsync();
                    break;
                }
            case PasswordVerificationResult.Failed:
                return UserErrors.IncorrectCredentials;
        }

        try
        {
            await publishEndpoint.Publish(new NotificationDto
            {
                Id = Guid.NewGuid(),
                Message = "test notification",
                Recipients = mapper.Map<List<UserDto>>(await context.Users.Take(2).ToListAsync())
            });
            return await jwtService.Authenticate(user, "web");
        }
        catch (Exception)
        {
            return Error.Failure("Login.Error", "Unable to login user");
        }
    }

    public async Task<Result<LoginResponse>> LoginWithRefreshToken(LoginWithRefreshToken request)
    {
        // Deleting a refresh token is a soft delete; a deleted (revoked) token must not renew a session.
        var details = await context.RefreshTokens.FirstOrDefaultAsync(item =>
            item.Token == request.RefreshToken && !item.DeletedAt.HasValue);

        if (details == null)
            return Error.NotFound("Token.NotFound",
                "This sign-in is no longer valid. Sign in again.");
        if (details.Expiry < DateTime.UtcNow)
            return Error.NotFound("Token.Expired", "This sign-in has expired. Sign in again.");
        if (await context.Users.AnyAsync(user => user.Id == details.UserId && user.IsDisabled)) return AccountDisabled;

        return await jwtService.AuthenticateById(details.UserId, "web");
    }

    public async Task<Result> ForgotPassword(ForgotPasswordRequest request)
    {
        if (!emailService.IsConfigured) return AuthErrors.EmailNotConfigured;

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user == null)
        {
            return UserErrors.NotFoundByEmail(request.Email);
        }

        var partialUrl = httpContextAccessor.HttpContext?.Request.Headers.Origin;
        var token = await userManager.GeneratePasswordResetTokenAsync(user);

        var key = Guid.NewGuid().ToString();

        var reset = new PasswordReset
        {
            UserId = user.Id,
            Token = token,
            KeyName = key,
            CreatedAt = DateTime.UtcNow
        };
        await context.PasswordResets.AddAsync(reset);

        await context.SaveChangesAsync();

        var url = $"{partialUrl}/reset-password?key={key}";

        try
        {
            emailService.SendMail(user.FirstName, user.Email, "Password Reset", url, []);
        }
        catch (Exception ex) when (EmailTransportFailure.Is(ex))
        {
            // Keep the audit row, but make this failed/ambiguous delivery's key unusable.
            // Other reset links are unaffected. SMTP work is never retried inside the request.
            context.PasswordResets.Remove(reset);
            await context.SaveChangesAsync();
            return AuthErrors.EmailUnavailable;
        }
        return Result.Success();
    }

    public async Task<Result<PasswordChangeResponse>> SetPassword(SetPasswordRequest model)
    {
        var tokenDetails = await context.PasswordResets.FirstOrDefaultAsync(c => c.KeyName == model.Token);

        if (tokenDetails == null)
        {
            return AuthErrors.NotFound;
        }

        if (tokenDetails.CreatedAt.AddDays(2) < DateTime.UtcNow)
        {
            return AuthErrors.TokenExpired;
        }

        var user = await userManager.FindByIdAsync(tokenDetails.UserId.ToString());

        if (user == null) return UserErrors.NotFound(tokenDetails.UserId);

        var result = await userManager.ResetPasswordAsync(user, tokenDetails.Token, model.Password);

        if (!result.Succeeded)
            return new PasswordChangeResponse
            {
                Success = false,
                Errors = result.Errors.Select(item => item.Description)
            };
        user.EmailConfirmed = true;
        return new PasswordChangeResponse
        {
            Success = true
        };
    }

    public async Task<Result<PasswordChangeResponse>> ResetPassword(ChangePasswordRequest model, Guid userId)
    {
        var user = await context.Users.FirstOrDefaultAsync(item => item.Id == userId);

        if (user == null) return UserErrors.NotFound(userId);

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, model.NewPassword);
        if (result.Succeeded)
        {
            return new PasswordChangeResponse
            {
                Success = true
            };
        }

        return new PasswordChangeResponse
        {
            Success = false,
            Errors = result.Errors.Select(item => item.Description)
        };
    }

    public async Task<Result<PasswordChangeResponse>> ChangePassword(UserPasswordChangeRequest model, Guid userId)
    {
        if (model.NewPassword != model.ConfirmNewPassword)
        {
            return Error.Validation("NewPassword.Invalid", "New Passwords do not match");
        }

        if (string.IsNullOrWhiteSpace(model.NewPassword) || model.NewPassword.Length < 8)
        {
            return Error.Validation("NewPassword.Invalid", "New Password must be at least 8 characters");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user == null) return UserErrors.NotFound(userId);

        var result = await userManager.ChangePasswordAsync(user, model.NewPassword, model.NewPassword);

        if (!result.Succeeded)
        {
            return new PasswordChangeResponse
            {
                Success = false,
                Errors = result.Errors.Select(item => item.Description)
            };
        }

        return new PasswordChangeResponse
        {
            Success = true
        };
    }
}