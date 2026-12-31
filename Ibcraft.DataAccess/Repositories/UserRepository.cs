
using Ibcraft.Application.Interfaces.Repositories;
using Ibcraft.Application.Entity;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Ibcraft.DataAccess.Repositories
{
    public class UserRepository : IUserRepository
    {
        private readonly IbCraftDbContext _dbContext;

        public UserRepository(IbCraftDbContext dbContext) { 
            _dbContext = dbContext;
        }


        public async Task<UserEntity> GetByNikname(string nikname)
        {
            var userEntity = await _dbContext.Users
                .FirstOrDefaultAsync (u => u.Nikname == nikname);  

            return userEntity ?? null!;
        }

        public async Task<UserEntity?> GetUserByRefreshTokenAsync(string refreshToken)
        {
            var user = await _dbContext.Users.FirstOrDefaultAsync(x => x.RefreshToken == refreshToken);

            return user;
        }

        public async Task<bool> UpdateNikname(Guid id, string nikname)
        {
            var stamp = Guid.NewGuid().ToString();
            return await _dbContext.Users
                .Where(u => u.Id == id && !_dbContext.Questions.Any(q => q.UserId == u.Id && q.Status == "Approved") && !_dbContext.MinecraftPlayers.Any(p => p.UserId == u.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Nikname, nikname)
                    .SetProperty(u => u.ConcurrencyStamp, stamp)) == 1;
        }


        public async Task DeleteUser(Guid id)
        {
            await _dbContext.Users
                .Where (u => u.Id == id)
                .ExecuteDeleteAsync();
        }

        public async Task<bool> UpdateAvatarUrl(Guid UserId, string url)
        {
            var user = await _dbContext.Users
                .FirstOrDefaultAsync(u => u.Id == UserId);

            if (user == null)
            {
                return false;
            }

            user.UserAvatar = url;
            await _dbContext.SaveChangesAsync();
            return true;
        }


    }
}
