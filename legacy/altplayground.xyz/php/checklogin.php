<?php 

    // First we execute our common code to connection to the database and start the session 
    require("common.php"); 
    $login_ok = false; 
	$uname_check = strval($_GET['name']); 
	$pw_check = strval($_GET['password']);
	 
    if(empty($uname_check) || empty($pw_check))
    {
        echo "Failed-Empty";
        die();
    }

    //Let's make sure the IP address has not requested a login (or create user) too recently 
    //=========================================================================================================
    $ip = $_SERVER['REMOTE_ADDR'];
    $query_ipcheck = "
        SELECT
            time
        FROM iplogintracking
        WHERE
            ip = :ip
        ";

    $queryparams_ipcheck = array(
        ':ip' => $ip
        );

    try 
    { 
        // These two statements run the query against your database table. 
        $stmt_checkip = $db->prepare($query_ipcheck); 
        $result_checkip = $stmt_checkip->execute($queryparams_ipcheck); 
    } 
    catch(PDOException $ex) 
    { 
        echo "Failed-PDOException-IPCHECK";
        die();
    }  

    $datetime_now = new DateTime();
    $datetime_now->getTimestamp();

    $row_checkip = $stmt_checkip->fetch();
    if($row_checkip)
    {
        //IP address found, so we check the time of last login compared to now
        $time_last = strtotime($row_checkip['time']);
        $time_now = strtotime($datetime_now->format('Y-m-d H:i:s'));
        $delta = $time_now - $time_last;

        if($delta < 2) {
            //Login too fast
            //Update last time attempted
            $strdate = $datetime_now->format('Y-m-d H:i:s');
            $query_updateiptime = "
            UPDATE iplogintracking
            SET time= :time
            WHERE ip= :ip";
            $query_params = array(
                ':time' => $strdate,
                ':ip' => $ip,
            );
            try 
            { 
                // Execute the query to create the user 
                $stmt = $db->prepare($query_updateiptime); 
                $result = $stmt->execute($query_params ); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException-UPDATEIPTIME-FailedFloodTest";
                die();
            }
            //Fail as this is flood request
            echo "Failed-LastLoginWithin2Seconds";
            die();
        }
        else {
            //OK (just update the ip table with the latest login time)
            //Update last time attempted
            $strdate = $datetime_now->format('Y-m-d H:i:s');
            $query_updateiptime = "
            UPDATE iplogintracking
            SET time= :time
            WHERE ip= :ip";
            $query_params = array(
                ':time' => $strdate,
                ':ip' => $ip,
            );
            try 
            { 
                // Execute the query to create the user 
                $stmt = $db->prepare($query_updateiptime); 
                $result = $stmt->execute($query_params); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException-UPDATEIPTIME-PassedFloodTest";
                echo $ex->getMessage();
                die();
            }
        }
    }
    else 
    {
        //IP not found, so we add a row
        $query_insertnewiptime = "
        INSERT INTO iplogintracking(
            ip,
            time
        ) VALUES (
            :ip,
            :time
        )
        ";
        $queryparams_ipcheck = array(
            ':ip' => $ip,
            ':time' => $datetime_now->format('Y-m-d H:i:s')
            );

        try 
        { 
            // Execute the query to create the user 
            $stmt = $db->prepare($query_insertnewiptime); 
            $result = $stmt->execute($queryparams_ipcheck); 
        } 
        catch(PDOException $ex) 
        { 
            echo "Failed-PDOException-NEWIPTIMEADD";
            die();
        } 
    }
    //=========================================================================================================

	 // We will use this SQL query to see whether the username entered by the 
     // user is already in use.  A SELECT query is used to retrieve data from the database. 
     // :username is a special token, we will substitute a real value in its place when 
     // we execute the query. 
        $query_check = " 
            SELECT 
                id, 
                username, 
                password, 
                salt,
                trusted, 
                highscore 
            FROM users 
            WHERE 
                username = :username 
        "; 
         
     // This contains the definitions for any special tokens that we place in 
     // our SQL query.  In this case, we are defining a value for the token 
     // :username.  It is possible to insert $_POST['username'] directly into 
     // your $query string; however doing so is very insecure and opens your 
     // code up to SQL injection exploits.  Using tokens prevents this. 
     // For more information on SQL injections, see Wikipedia: 
     // http://en.wikipedia.org/wiki/SQL_Injection 
        $query_params_check = array( 
            ':username' => $uname_check 
        ); 
         
        try 
        { 
            // These two statements run the query against your database table. 
            $stmt_check = $db->prepare($query_check); 
            $result_check = $stmt_check->execute($query_params_check); 
        } 
        catch(PDOException $ex) 
        { 
			echo "Failed-PDOException";
			die();
            //die("Failed to run query: " . $ex->getMessage()); 
        } 
         

        // Retrieve the user data from the database.  If $row is false, then the username 
        // they entered is not registered. 
        $row_check = $stmt_check->fetch(); 
        if($row_check) 
        { 
            // Using the password submitted by the user and the salt stored in the database, 
            // we now check to see whether the passwords match by hashing the submitted password 
            // and comparing it to the hashed version already stored in the database. 
			
			//echo $row_check['salt'];
			
            $checker = hash('sha256', $pw_check . $row_check['salt']); 
            
			for($rcount = 0; $rcount < 65536; $rcount++) 
            { 
                $checker = hash('sha256', $checker . $row_check['salt']); 
            } 

            if($checker === $row_check['password']) 
            { 
                // If they do, then we flip this to true 
                $login_ok = true; 
            } 
        } 
 
		 
        // If the user logged in successfully, then we send them to the private members-only page 
        // Otherwise, we display a login failed message and show the login form again 
        if($login_ok) 
        { 
            //Now we need to update user list with last login time, the ip address and also set the flag that a new session is avaliable        

            $strdate = $datetime_now->format('Y-m-d H:i:s'); // should already be set from earlier, but do anyway just in case
            $query_updateusertablle = "
            UPDATE users
            SET newsessionavailable = 1, lastlogintime = :time, lastloginip = :ip
            WHERE username = :username
            ";

            $query_params = array(
                ':time' => $strdate,
                ':ip' => $ip,
                ':username' => $uname_check 
            );

            try 
            { 
                // Execute the query to create the user 
                $stmt = $db->prepare($query_updateusertablle); 
                $result = $stmt->execute($query_params); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException-UpdatingUserTableWithLoginTimeEtc: ". $ex->getMessage();
                die();
            } 


            //Now we need to check that there are not any outstanding sessions. If there are, then we delete them
            $query_check = " 
            DELETE FROM 
                currentsessions 
            WHERE 
                username = :username 
             "; 
         
            $query_params_check = array( 
                ':username' => $uname_check 
            ); 
         
            try 
            { 
                $stmt_check = $db->prepare($query_check); 
                $result_check = $stmt_check->execute($query_params_check); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException- Deleting possible sessions";
                echo $ex->getMessage();
                die();
            } 

            echo "Success!";
			die();
		}
        else 
        { 
			echo "Login Failed!";
			die();
        } 
